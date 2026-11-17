using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// Where the arrangement of panels is kept.
/// </summary>
/// <remarks>
/// <para>
/// <b>The default layout is a file rather than code, and that is forced.</b> Dear ImGui can build
/// a dock tree programmatically, but only through its internal <c>DockBuilder</c> API, which the
/// binding does not expose. What it does expose is loading and saving the ini document the library
/// writes for itself — so a default arrangement ships as the file the library would have written
/// if somebody had arranged it by hand. That is a smaller surface to depend on than an internal
/// API, and it has the pleasant property that a layout can be captured from a running editor.
/// </para>
/// <para>
/// <b>The path is handed to the library rather than used here.</b> Dear ImGui saves on its own
/// schedule — a few seconds after something moves, not on a frame boundary — so taking that over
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

    /// <summary>What Dear ImGui calls the window part of its file; a section is <c>[Window][name]</c>.</summary>
    private const string WindowSection = "[Window][";

    /// <summary>The part of the file that holds the dock tree, where each dock names its tab in front.</summary>
    private const string DockingSection = "[Docking][Data]";

    /// <summary>Points the interface at a file, seeding it if there is nothing there yet.</summary>
    /// <param name="io">The interface's settings.</param>
    /// <param name="path">The file.</param>
    /// <param name="fallback">What to start from when there is no file yet.</param>
    /// <param name="renamed">Windows renamed since the file might have been saved; see <see cref="Renamed"/>.</param>
    public static void Attach(ImGuiIOPtr io, string path, string? fallback, IReadOnlyDictionary<string, string>? renamed = null)
    {
        // Loaded here rather than left to the library, because the library only reads the file at
        // the first frame and there is nothing to read the first time the editor is ever run.
        // Seeding from the default has to happen before then. Read here rather than by the library
        // as well, so that a window renamed since is found under the name it has now.
        if (File.Exists(path))
        {
            io.NativePtr->IniFilename = (byte*)Remember(path);
            string ini = File.ReadAllText(path);
            ImGui.LoadIniSettingsFromMemory(renamed is { Count: > 0 } ? Renamed(ini, renamed) : ini);
            return;
        }

        if (fallback is { Length: > 0 })
        {
            ImGui.LoadIniSettingsFromMemory(fallback);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        io.NativePtr->IniFilename = (byte*)Remember(path);
    }

    /// <summary>
    /// A layout file as it would have been saved with the windows called what they are now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two things in the file follow from a window's name.</b> Its own section is headed with
    /// the name, from <c>###</c> on when the name has one (<c>imgui.cpp:15323</c> at
    /// <c>v1.91.6-docking</c>), and the section's identity is the name's hash (<c>:15385</c>). And
    /// each dock names the tab in front, <c>Selected=</c> (<c>:20448</c>), by the tab's identity,
    /// which is the hash of <c>#TAB</c> seeded with the window's (<c>:4364</c>). Everything else
    /// about the window — its place, its dock, where its tab is among the dock's — is inside its
    /// section, and moves with the heading.
    /// </para>
    /// <para>
    /// <b>The hashes are the library's own</b>, asked of it rather than worked out here. Dear ImGui
    /// 1.91.6 hashes with CRC-32C unless built to use the CRC-32 it used before
    /// (<c>imgui.cpp:2215-2221</c>); a copy of either here would be right only while the build
    /// agreed with it.
    /// </para>
    /// <para>
    /// A window whose new name the file already has is left alone: that file was saved since the
    /// change, and what it says under the old name is older than what it says under the new.
    /// </para>
    /// </remarks>
    /// <param name="ini">The file, as Dear ImGui wrote it.</param>
    /// <param name="renamed">Each window's name then, and its name now.</param>
    internal static string Renamed(string ini, IReadOnlyDictionary<string, string> renamed)
    {
        string[] lines = ini.Split('\n');
        var headings = new HashSet<string>(lines.Select(line => line.TrimEnd('\r')), StringComparer.Ordinal);
        var headed = new Dictionary<string, string>(StringComparer.Ordinal);
        var tabs = new Dictionary<uint, uint>();

        foreach ((string was, string now) in renamed)
        {
            string then = WindowSection + SettingsName(was) + "]";
            string after = WindowSection + SettingsName(now) + "]";

            if (then != after && headings.Contains(then) && !headings.Contains(after))
            {
                headed[then] = after;
                tabs[TabOf(was)] = TabOf(now);
            }
        }

        bool docking = false;

        for (int at = 0; at < lines.Length; at++)
        {
            string line = lines[at].TrimEnd('\r');
            string end = lines[at][line.Length..];

            if (line.StartsWith('['))
            {
                docking = line == DockingSection;

                if (headed.TryGetValue(line, out string? heading))
                {
                    lines[at] = heading + end;
                }
            }
            else if (docking)
            {
                lines[at] = SelectedTab().Replace(line, match =>
                    tabs.TryGetValue(uint.Parse(match.Groups[1].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture), out uint tab)
                        ? $"Selected=0x{tab:X8}"
                        : match.Value) + end;
            }
        }

        return string.Join('\n', lines);
    }

    /// <summary>What the library heads a window's section with: its name, from <c>###</c> on if it has one.</summary>
    private static string SettingsName(string window)
    {
        int id = window.IndexOf("###", StringComparison.Ordinal);
        return id < 0 ? window : window[id..];
    }

    /// <summary>The identity of a window's tab in a dock, as the library works it out.</summary>
    private static uint TabOf(string window) => igImHashStr("#TAB", 0, igImHashStr(window, 0, 0));

    /// <summary>A dock's tab in front, in the library's own spelling of it.</summary>
    [GeneratedRegex("Selected=0x([0-9A-Fa-f]{8})")]
    private static partial Regex SelectedTab();

    /// <summary>The library's hash of a name, <c>ImHashStr</c>; a size of zero reads to the name's end.</summary>
    [LibraryImport("cimgui", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint igImHashStr(string data, nuint size, uint seed);

    private static IntPtr Remember(string path)
    {
        if (_path != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_path);
        }

        _path = Marshal.StringToHGlobalAnsi(path);
        return _path;
    }
}
