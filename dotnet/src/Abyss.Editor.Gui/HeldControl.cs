using System.Runtime.InteropServices;

namespace Abyss.Editor.Gui;

/// <summary>
/// Which control a person is holding: the one pressed and not yet let go, or being typed into.
/// </summary>
/// <remarks>
/// <para>
/// <b>The library's own answer, from its internal header.</b> Dear ImGui keeps the held control as
/// its context's <c>ActiveId</c> and reads it out with <c>GetActiveID</c> (<c>imgui_internal.h</c>
/// at <c>v1.91.6-docking</c>, lines 2289 and 3300), which the binding generates no wrapper for;
/// the native library exports it anyway, as it does the dock builder — see <see cref="DockLayout"/>
/// for what depending on internal API means here.
/// </para>
/// <para>
/// A control's id is the same from one frame to the next, and differs from every other control's,
/// which is what lets a caller tell one drag from the next: the id is zero on the frame between
/// them. <c>IsItemActive</c> answers the same question about one control, straight after it is
/// drawn; this answers it for the whole frame, once everything has been.
/// </para>
/// </remarks>
public static partial class HeldControl
{
    private const string Library = "cimgui";

    /// <summary>The held control's id, or zero when nothing is held. Inside a frame.</summary>
    public static uint Id => igGetActiveID();

    /// <summary>
    /// Lets go of the held control, as a box being typed into gives up the keyboard while the window
    /// it is in keeps it: the library's <c>ClearActiveID</c> (<c>imgui_internal.h</c> at
    /// <c>v1.91.6-docking</c>, line 3304). Inside a frame.
    /// </summary>
    public static void LetGo() => igClearActiveID();

    /// <summary>
    /// Holds what is pressed in the window being drawn as a control known by <paramref name="id"/>,
    /// though no control is drawn there: a rectangle dragged out over a panel's empty space. Held,
    /// nothing else is hovered or pressed, and a press on a window's empty space moves no window,
    /// which it would otherwise (<c>imgui.cpp</c> at <c>v1.91.6-docking</c>, lines 5094–5112): the
    /// library's <c>SetActiveID</c> with the window being drawn, <c>GetCurrentWindow</c>
    /// (<c>imgui_internal.h</c>, lines 3302 and 3198). Kept held with <see cref="KeepHolding"/>
    /// every frame after, and let go of with <see cref="LetGo"/>. Inside a frame.
    /// </summary>
    public static void Hold(uint id) => igSetActiveID(id, igGetCurrentWindow());

    /// <summary>
    /// Keeps holding what <see cref="Hold"/> held, for one more frame: the library lets go of a held
    /// control no frame has said is still there (<c>imgui.cpp</c> at <c>v1.91.6-docking</c>, lines
    /// 5361–5368), which drawing a control says, and this, <c>KeepAliveID</c>
    /// (<c>imgui_internal.h</c>, line 3307), says for one that is not drawn. Inside a frame.
    /// </summary>
    public static void KeepHolding(uint id) => igKeepAliveID(id);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igSetActiveID(uint id, nint window);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial nint igGetCurrentWindow();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igKeepAliveID(uint id);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint igGetActiveID();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igClearActiveID();
}
