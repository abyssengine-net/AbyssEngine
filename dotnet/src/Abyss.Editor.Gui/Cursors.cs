using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The pointer's shape: a resize arrow over a splitter, a text bar over a text field.
/// </summary>
/// <remarks>
/// <para>
/// <b>The library decides and the platform shows.</b> Dear ImGui works out every frame what the
/// pointer should look like - a splitter between two panels asks for a left-right arrow, a panel's
/// corner for a diagonal one - and leaves showing it to its platform backend. This is that part of
/// the backend. Without it the only sign that an edge can be dragged is dragging it.
/// </para>
/// <para>
/// <b>The mapping is Dear ImGui's own Windows backend's</b> (<c>backends/imgui_impl_win32.cpp</c> at
/// <c>v1.91.6-docking</c>, lines 258 to 287), reimplemented rather than copied, onto the engine's
/// shapes - which are CSS's names, as Bevy's are. winit turns those into the same Win32 cursors that
/// backend loads (winit 0.30.13, <c>src/platform_impl/windows/util.rs</c>, lines 165 to 181).
/// </para>
/// <para>
/// <b>Every window is told the same shape.</b> A shape belongs to a window, and the platform shows
/// the one belonging to the window under the pointer - which is exactly what the Windows backend
/// gets by answering <c>WM_SETCURSOR</c> the same way in all of them. So the main window and every
/// panel's window get the shape, every frame, and the engine ignores it when nothing changed.
/// </para>
/// </remarks>
public sealed partial class GuiRuntime
{
    /// <summary>The shape the interface asked the pointer to take in the last frame.</summary>
    public CursorShape Cursor { get; private set; }

    /// <summary>The engine's shape for one of Dear ImGui's.</summary>
    /// <remarks>
    /// <c>None</c> asks for no pointer at all, which nothing in this editor asks for; it is the
    /// ordinary arrow rather than a pointer that vanishes.
    /// </remarks>
    internal static CursorShape Shape(ImGuiMouseCursor cursor) => cursor switch
    {
        ImGuiMouseCursor.TextInput => CursorShape.Text,
        ImGuiMouseCursor.ResizeAll => CursorShape.Move,
        ImGuiMouseCursor.ResizeNS => CursorShape.ResizeNS,
        ImGuiMouseCursor.ResizeEW => CursorShape.ResizeEW,
        ImGuiMouseCursor.ResizeNESW => CursorShape.ResizeNESW,
        ImGuiMouseCursor.ResizeNWSE => CursorShape.ResizeNWSE,
        ImGuiMouseCursor.Hand => CursorShape.Pointer,
        ImGuiMouseCursor.NotAllowed => CursorShape.NotAllowed,
        _ => CursorShape.Default,
    };

    /// <summary>Passes this frame's shape to every window the interface is in.</summary>
    private void ShowCursor()
    {
        if ((ImGui.GetIO().ConfigFlags & ImGuiConfigFlags.NoMouseCursorChange) != 0)
        {
            return;
        }

        Cursor = Shape(ImGui.GetMouseCursor());

        // False for a world with no main window, which is every headless one; nothing to show.
        _world.SetCursor(WindowId.Primary, Cursor);

        foreach (WindowId window in _made)
        {
            _world.SetCursor(window, Cursor);
        }
    }
}
