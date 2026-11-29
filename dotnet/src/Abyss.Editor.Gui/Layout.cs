using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Where the panel arrangement is kept: the layout file, seeded from
/// <see cref="GuiOptions.DefaultLayout"/> when there is none yet.
/// </summary>
/// <remarks>
/// The path is handed to the library instead of being saved here, since Dear ImGui saves on its own
/// schedule (a few seconds after something moves, not on a frame boundary), and taking that over would
/// mean reimplementing it. This owns the string, because the library keeps a pointer to it, not a
/// copy.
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
