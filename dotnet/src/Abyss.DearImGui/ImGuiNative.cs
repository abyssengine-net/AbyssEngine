using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Runtime marshalling is off for the whole assembly, as in the engine's own bindings: every type that
// crosses into the library is blittable by construction, so a call converts nothing, and a struct is
// passed by value the platform's way, which the source-generated calls refuse to with marshalling on.
[assembly: DisableRuntimeMarshalling]

namespace Abyss.DearImGui;

/// <summary>The library's calls as cimgui exports them, <c>igButton</c> and <c>ImDrawList_AddText_Vec2</c>, each taking what the library takes.</summary>
public static unsafe partial class ImGuiNative
{
    /// <summary>The library's name, as .NET finds it beside the binding: <c>cimgui.dll</c>, <c>libcimgui.so</c>, <c>libcimgui.dylib</c>.</summary>
    public const string Library = "cimgui";

    /// <summary>
    /// Sets the platform's call for where a viewport's window is, which returns a vector and so is
    /// set through cimgui's own call: it gives the library one that writes the vector where it is
    /// asked to (cimgui.cpp, <c>ImGuiPlatformIO_Set_Platform_GetWindowPos</c>), which cimgui does not
    /// describe.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void ImGuiPlatformIO_Set_Platform_GetWindowPos(ImGuiPlatformIO* platform_io, nint funcPtr);

    /// <summary>Sets the platform's call for how big a viewport's window is, as <see cref="ImGuiPlatformIO_Set_Platform_GetWindowPos"/> does where it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void ImGuiPlatformIO_Set_Platform_GetWindowSize(ImGuiPlatformIO* platform_io, nint funcPtr);
}
