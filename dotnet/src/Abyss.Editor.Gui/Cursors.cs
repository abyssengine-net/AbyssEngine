using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The pointer's shape: a resize arrow over a splitter, a text bar over a text field.
/// </summary>
/// <remarks>
/// <para>
/// Dear ImGui decides each frame what the pointer should look like (a left-right arrow over a splitter
/// between panels, a diagonal one over a panel's corner) and leaves showing it to the platform backend;
/// this is that part of the backend. The mapping is Dear ImGui's Windows backend's
/// (<c>backends/imgui_impl_win32.cpp</c> at <c>v1.93.1-docking</c>, lines 285 to 316), reimplemented,
/// onto the engine's shapes, which use CSS names as Bevy's do; winit turns them into the same Win32
/// cursors that backend loads (winit 0.30.13, <c>src/platform_impl/windows/util.rs</c>, lines 165 to 181).
/// </para>
/// <para>
/// Every window gets the same shape every frame, since the system shows the shape of the window under
/// the pointer, which the Windows backend achieves by answering <c>WM_SETCURSOR</c> the same way in all
/// of them; the engine ignores an unchanged shape.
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
