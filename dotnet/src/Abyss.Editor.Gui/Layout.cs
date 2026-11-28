using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Where the arrangement of panels is kept.
/// </summary>
/// <remarks>
/// <para>
/// <b>The default layout is a file rather than code, and that is forced.</b> Dear ImGui can build
/// a dock tree programmatically, but only through its internal <c>DockBuilder</c> API, which the
/// binding does not expose. What it does expose is loading and saving the ini document the library
/// writes for itself - so a default arrangement ships as the file the library would have written
/// if somebody had arranged it by hand. That is a smaller surface to depend on than an internal
/// API, and it has the pleasant property that a layout can be captured from a running editor.
/// </para>
/// <para>
/// <b>The path is handed to the library rather than used here.</b> Dear ImGui saves on its own
/// schedule - a few seconds after something moves, not on a frame boundary - so taking that over
/// would mean reimplementing it badly. What this does is own the string, because the library keeps
/// a pointer to it rather than a copy.
/// </para>
/// </remarks>
internal static unsafe partial class Layout
{
    /// <summary>
    /// The path Dear ImGui is currently writing to, kept alive for the library to read.
    /// </summary>
    /// <remarks>
    /// <c>ImGuiIO::IniFilename</c> is a <c>const char*</c> the library holds and dereferences
    /// whenever it decides to save, which may be long after this call. A string marshalled for the
    /// duration of a call would be freed before then, and the failure would be a crash inside the
    /// library at an unrelated moment.
    /// </remarks>
    private static IntPtr _path;

    /// <summary>Points the interface at a file, seeding it if there is nothing there yet.</summary>
    /// <param name="io">The interface's settings.</param>
    /// <param name="path">The file.</param>
    /// <param name="fallback">What to start from when there is no file yet.</param>
    public static void Attach(ImGuiIOPtr io, string path, string? fallback)
    {
        // Loaded here rather than left to the library, because the library only reads the file at
        // the first frame and there is nothing to read the first time the editor is ever run.
        // Seeding from the default has to happen before then.
        if (File.Exists(path))
        {
            io.NativePtr->IniFilename = (byte*)Remember(path);
            ImGui.LoadIniSettingsFromMemory(File.ReadAllText(path));
            return;
        }

        if (fallback is { Length: > 0 })
        {
            ImGui.LoadIniSettingsFromMemory(fallback);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        io.NativePtr->IniFilename = (byte*)Remember(path);
    }

    // UTF-8 on every system: Dear ImGui opens the file by a UTF-8 name, widened on Windows
    // (imgui.cpp, ImFileOpen), where the ANSI code page would lose a user folder named in another script.
    private static IntPtr Remember(string path)
    {
        if (_path != IntPtr.Zero)
        {
            Marshal.FreeCoTaskMem(_path);
        }

        _path = Marshal.StringToCoTaskMemUTF8(path);
        return _path;
    }
}
