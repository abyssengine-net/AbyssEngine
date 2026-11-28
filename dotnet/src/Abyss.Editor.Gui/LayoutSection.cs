using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Abyss.Editor.Gui;

/// <summary>
/// A few lines of the caller's own, kept in the layout file beside the arrangement of panels.
/// </summary>
/// <remarks>
/// <para>
/// <b>For what belongs to the layout and that Dear ImGui does not keep</b> - which panels are
/// closed, above all. The library remembers where every window was and how the docks were split,
/// but whether a window is open is the application's business, so a panel somebody closed would
/// come back at the next start while the rest of the arrangement stayed as they left it.
/// </para>
/// <para>
/// <b>In the library's own file, through the library's own mechanism.</b> A settings handler is
/// how Dear ImGui keeps its windows and its docks in that file, and registering one more puts
/// these lines in the same file, saved on the same schedule and reset with it. A second file
/// beside it would be two things to keep in step, one of which is written on a timer the other
/// knows nothing about.
/// </para>
/// </remarks>
public sealed class LayoutSection
{
    private readonly Func<IEnumerable<string>> _write;
    private readonly Action<IReadOnlyList<string>> _read;

    /// <summary>Describes a section.</summary>
    /// <param name="name">
    /// What the section is called in the file, as <c>[Abyss][name]</c>. Unique among one runtime's
    /// sections, with no square brackets in it.
    /// </param>
    /// <param name="write">
    /// The lines to keep, asked for whenever the library saves. None may be empty or contain a line
    /// break, and none may start with a square bracket, which the library reads as a new section.
    /// </param>
    /// <param name="read">
    /// Given the lines that were kept, after the file is loaded - an empty list if it has none,
    /// which is a file written before the section existed.
    /// </param>
    public LayoutSection(string name, Func<IEnumerable<string>> write, Action<IReadOnlyList<string>> read)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        if (name.AsSpan().IndexOfAny('[', ']') >= 0)
        {
            throw new ArgumentException("A section's name cannot contain square brackets.", nameof(name));
        }

        Name = name;
        _write = write;
        _read = read;
    }

    /// <summary>What the section is called in the file.</summary>
    public string Name { get; }

    /// <summary>
    /// Says the lines have changed, so the library saves them with its next write.
    /// </summary>
    /// <remarks>
    /// The library saves a few seconds after something changes rather than at once, and only
    /// knows to for what it keeps itself. Nothing happens for a section no runtime installed -
    /// a test's, say, or one given to a runtime with nowhere to save.
    /// </remarks>
    public void Changed()
    {
        if (Installed)
        {
            LayoutSections.MarkChanged();
        }
    }

    /// <summary>Whether a runtime has registered this section with the library.</summary>
    internal bool Installed { get; set; }

    internal IEnumerable<string> Write() => _write();

    internal void Read(IReadOnlyList<string> lines) => _read(lines);
}

/// <summary>
/// The settings handler that keeps a runtime's <see cref="LayoutSection"/>s in the layout file.
/// </summary>
/// <remarks>
/// <para>
/// One handler, under the type name <c>Abyss</c>, with one entry per section: the file gets
/// <c>[Abyss][Panels]</c> followed by that section's lines, in the same format as the library's own
/// <c>[Window][Name]</c> entries. Registered before the file is loaded, which is the only time the
/// library reads it.
/// </para>
/// <para>
/// <b>Internal API, and why that is acceptable here.</b> <c>AddSettingsHandler</c> is declared in
/// <c>imgui_internal.h</c>, not the public header, and the binding does not wrap it; <c>cimgui.dll</c>
/// exports it anyway, as it does the dock builder this editor already uses. The structure it takes
/// is mirrored from <c>imgui_internal.h</c> at <c>v1.91.6-docking</c>, lines 2054 to 2067; the
/// library copies it, so only the name it points at has to outlive the call.
/// </para>
/// <para>
/// <b>Nothing may be thrown through the library</b>, as with the viewport callbacks: each callback
/// catches, keeps the first failure, and the runtime rethrows it from the managed call that set the
/// library reading or writing.
/// </para>
/// </remarks>
internal sealed unsafe class LayoutSections : IDisposable
{
    private const string Library = "cimgui";
    private const string TypeName = "Abyss";

    private readonly LayoutSection[] _sections;
    private readonly List<string>[] _lines;
    private GCHandle _self;
    private IntPtr _typeName;
    private ExceptionDispatchInfo? _failure;

    private LayoutSections(LayoutSection[] sections)
    {
        _sections = sections;
        _lines = sections.Select(_ => new List<string>()).ToArray();
    }

    /// <summary>
    /// Registers a runtime's sections with the current context, or does nothing when there are none.
    /// </summary>
    /// <exception cref="ArgumentException">If two sections have the same name.</exception>
    public static LayoutSections? Install(IReadOnlyList<LayoutSection> sections)
    {
        if (sections.Count == 0)
        {
            return null;
        }

        if (sections.Select(section => section.Name).Distinct(StringComparer.Ordinal).Count() != sections.Count)
        {
            throw new ArgumentException("Two layout sections have the same name.", nameof(sections));
        }

        var installed = new LayoutSections([.. sections]);
        installed.Register();
        return installed;
    }

    /// <summary>Tells the library that something it saves has changed; see <see cref="LayoutSection.Changed"/>.</summary>
    public static void MarkChanged()
    {
        if (ImGuiNET.ImGui.GetCurrentContext() != IntPtr.Zero)
        {
            igMarkIniSettingsDirty_Nil();
        }
    }

    /// <summary>Rethrows the first thing a callback failed with, if anything did.</summary>
    public void Rethrow()
    {
        ExceptionDispatchInfo? failure = _failure;
        _failure = null;
        failure?.Throw();
    }

    /// <summary>Lets go of what the library was pointing at. After the context is destroyed.</summary>
    public void Dispose()
    {
        foreach (LayoutSection section in _sections)
        {
            section.Installed = false;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }

        if (_typeName != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_typeName);
            _typeName = IntPtr.Zero;
        }
    }

    private void Register()
    {
        _self = GCHandle.Alloc(this);

        // The library keeps this pointer rather than a copy of the text, so it lives until Dispose.
        _typeName = Marshal.StringToHGlobalAnsi(TypeName);

        var handler = new Handler
        {
            TypeName = (byte*)_typeName,
            TypeHash = igImHashStr((byte*)_typeName, 0, 0),
            ReadInitFn = &OnReadInit,
            ReadOpenFn = &OnReadOpen,
            ReadLineFn = &OnReadLine,
            ApplyAllFn = &OnApplyAll,
            WriteAllFn = &OnWriteAll,
            UserData = (void*)GCHandle.ToIntPtr(_self),
        };

        igAddSettingsHandler(&handler);

        foreach (LayoutSection section in _sections)
        {
            section.Installed = true;
        }
    }

    private static LayoutSections? Of(Handler* handler) =>
        handler == null || handler->UserData == null
            ? null
            : GCHandle.FromIntPtr((IntPtr)handler->UserData).Target as LayoutSections;

    private void Fail(Exception error) => _failure ??= ExceptionDispatchInfo.Capture(error);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnReadInit(IntPtr context, Handler* handler)
    {
        if (Of(handler) is not { } sections)
        {
            return;
        }

        foreach (List<string> lines in sections._lines)
        {
            lines.Clear();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* OnReadOpen(IntPtr context, Handler* handler, byte* name)
    {
        if (Of(handler) is not { } sections)
        {
            return null;
        }

        try
        {
            string wanted = Marshal.PtrToStringUTF8((IntPtr)name) ?? string.Empty;
            int at = Array.FindIndex(sections._sections, section => section.Name == wanted);

            // One past the index, because null means "not mine" and the first section is zero.
            return at < 0 ? null : (void*)(at + 1);
        }
        catch (Exception error)
        {
            sections.Fail(error);
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnReadLine(IntPtr context, Handler* handler, void* entry, byte* line)
    {
        if (Of(handler) is not { } sections)
        {
            return;
        }

        try
        {
            string text = Marshal.PtrToStringUTF8((IntPtr)line) ?? string.Empty;
            if (text.Length > 0)
            {
                sections._lines[(int)(nint)entry - 1].Add(text);
            }
        }
        catch (Exception error)
        {
            sections.Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnApplyAll(IntPtr context, Handler* handler)
    {
        if (Of(handler) is not { } sections)
        {
            return;
        }

        for (int at = 0; at < sections._sections.Length; at++)
        {
            try
            {
                sections._sections[at].Read(sections._lines[at].ToArray());
            }
            catch (Exception error)
            {
                sections.Fail(error);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWriteAll(IntPtr context, Handler* handler, void* buffer)
    {
        if (Of(handler) is not { } sections)
        {
            return;
        }

        foreach (LayoutSection section in sections._sections)
        {
            try
            {
                var text = new StringBuilder();
                text.Append('[').Append(TypeName).Append("][").Append(section.Name).Append("]\n");

                foreach (string line in section.Write())
                {
                    if (line.Length == 0 || line[0] == '[' || line.AsSpan().IndexOfAny('\r', '\n') >= 0)
                    {
                        throw new InvalidOperationException(
                            $"layout section '{section.Name}' wrote a line the file cannot hold: '{line}'");
                    }

                    text.Append(line).Append('\n');
                }

                text.Append('\n');
                Append(buffer, text.ToString());
            }
            catch (Exception error)
            {
                sections.Fail(error);
            }
        }
    }

    private static void Append(void* buffer, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* start = bytes)
        {
            ImGuiTextBuffer_append(buffer, start, start + bytes.Length);
        }
    }

    /// <summary>
    /// <c>ImGuiSettingsHandler</c>, as <c>imgui_internal.h</c> declares it at <c>v1.91.6-docking</c>
    /// (lines 2054 to 2067).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Handler
    {
        public byte* TypeName;
        public uint TypeHash;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, void> ClearAllFn;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, void> ReadInitFn;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, byte*, void*> ReadOpenFn;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, void*, byte*, void> ReadLineFn;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, void> ApplyAllFn;
        public delegate* unmanaged[Cdecl]<IntPtr, Handler*, void*, void> WriteAllFn;
        public void* UserData;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void igAddSettingsHandler(Handler* handler);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern uint igImHashStr(byte* data, nuint size, uint seed);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void igMarkIniSettingsDirty_Nil();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void ImGuiTextBuffer_append(void* buffer, byte* text, byte* end);
}
