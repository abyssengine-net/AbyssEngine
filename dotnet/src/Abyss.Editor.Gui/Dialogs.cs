using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The editor's dialogs - a question, a report, a form over everything - each in a window of its own over
/// the middle of the main window, above every window of the editor's, which wait behind it until it closes.
/// </summary>
/// <remarks>
/// <para>
/// Not in the main window: a torn-off panel is a window the main one owns, which the platform keeps above
/// it, so a dialog drawn in the main window was found under any panel in front of it. In a window of its own
/// the dialog is above them, and the runtime holds them behind it (<see cref="GuiRuntime.DialogWindow"/>).
/// Where panels cannot be torn off, the library draws the dialog in the main window, which is then the only
/// one there is.
/// </para>
/// <para>
/// A dialog is opened with <c>ImGui.OpenPopup</c> and ended with <c>ImGui.EndPopup</c>, as the library's own
/// modal popups are; only its beginning is here.
/// </para>
/// </remarks>
public static unsafe class Dialogs
{
    /// <summary>Begins a dialog with no close button: true while it is open, when <c>ImGui.EndPopup</c> ends it.</summary>
    /// <param name="title">Its title, which is its popup's id too, as <c>ImGui.OpenPopup</c> was given it.</param>
    /// <param name="flags">How it is drawn.</param>
    public static bool Begin(string title, ImGuiWindowFlags flags)
    {
        Place();
        return ImGui.BeginPopupModal(title, flags);
    }

    /// <summary>Begins a dialog with a close button, which clears <paramref name="open"/>: true while it is open, when <c>ImGui.EndPopup</c> ends it.</summary>
    /// <param name="title">Its title, which is its popup's id too, as <c>ImGui.OpenPopup</c> was given it.</param>
    /// <param name="open">Cleared when its close button is clicked.</param>
    /// <param name="flags">How it is drawn.</param>
    public static bool Begin(string title, ref bool open, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        Place();
        return ImGui.BeginPopupModal(title, ref open, flags);
    }

    /// <summary>Puts the dialog about to begin over the middle of the main window as it opens, in a window of its own.</summary>
    private static void Place()
    {
        ImGuiViewportPtr main = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(main.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Its own window, as the library makes one for a dialog anyway where every floating panel is a
        // window (imgui.cpp:17106-17117 at v1.93.1-docking), said here so it does not depend on that; and
        // no taskbar button, which the library gives a dialog's window however the rest are set (:17810).
        // The rest as the library's own constructor sets them (imgui.h:2889).
        var kind = new ImGuiWindowClass
        {
            ParentViewportId = main.ID,
            ViewportFlagsOverrideSet = ImGuiViewportFlags.NoAutoMerge | ImGuiViewportFlags.NoTaskBarIcon,
            DockingAllowUnclassed = 1,
        };
        ImGui.SetNextWindowClass(&kind);
    }
}
