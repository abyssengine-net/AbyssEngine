using System.Numerics;
using System.Runtime.InteropServices;

namespace Abyss.DearImGui;

/// <summary>What a text field calls with what is being typed when its flags ask for a call (imgui.h, <c>ImGuiInputTextCallback</c>).</summary>
/// <returns>Zero, or for a character being typed, nonzero to refuse it.</returns>
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
public unsafe delegate int ImGuiInputTextCallback(ImGuiInputTextCallbackData* data);

/// <summary>What a window's size constraints call to have its size decided (imgui.h, <c>ImGuiSizeCallback</c>).</summary>
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
public unsafe delegate void ImGuiSizeCallback(ImGuiSizeCallbackData* data);

/// <summary>The platform's call that makes a window for a viewport (imgui.h, <c>ImGuiPlatformIO::Platform_CreateWindow</c>).</summary>
public delegate void Platform_CreateWindow(ImGuiViewportPtr vp);

/// <summary>The platform's call that closes a viewport's window.</summary>
public delegate void Platform_DestroyWindow(ImGuiViewportPtr vp);

/// <summary>The platform's call that shows a viewport's window, made hidden so its place, size and title are set first.</summary>
public delegate void Platform_ShowWindow(ImGuiViewportPtr vp);

/// <summary>The platform's call that moves a viewport's window.</summary>
public delegate void Platform_SetWindowPos(ImGuiViewportPtr vp, Vector2 pos);

/// <summary>The platform's call that says where a viewport's window is, writing it to <paramref name="outPos"/>; set with <see cref="ImGuiNative.ImGuiPlatformIO_Set_Platform_GetWindowPos"/>.</summary>
public unsafe delegate void Platform_GetWindowPos(ImGuiViewportPtr vp, Vector2* outPos);

/// <summary>The platform's call that sizes a viewport's window.</summary>
public delegate void Platform_SetWindowSize(ImGuiViewportPtr vp, Vector2 size);

/// <summary>The platform's call that says how big a viewport's window is, writing it to <paramref name="outSize"/>; set with <see cref="ImGuiNative.ImGuiPlatformIO_Set_Platform_GetWindowSize"/>.</summary>
public unsafe delegate void Platform_GetWindowSize(ImGuiViewportPtr vp, Vector2* outSize);

/// <summary>The platform's call that brings a viewport's window to the front with the keyboard's focus.</summary>
public delegate void Platform_SetWindowFocus(ImGuiViewportPtr vp);

/// <summary>The platform's call that says whether a viewport's window has the focus, nonzero for one that does.</summary>
public delegate byte Platform_GetWindowFocus(ImGuiViewportPtr vp);

/// <summary>The platform's call that says whether a viewport's window is minimized, nonzero for one that is.</summary>
public delegate byte Platform_GetWindowMinimized(ImGuiViewportPtr vp);

/// <summary>The platform's call that titles a viewport's window, with UTF-8 ending in a zero.</summary>
public delegate void Platform_SetWindowTitle(ImGuiViewportPtr vp, nint title);
