using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A few lines of the caller's own, kept in the layout file beside the panel arrangement.
/// </summary>
/// <remarks>
/// For layout state Dear ImGui does not keep, above all which panels are closed: the library
/// remembers window positions and dock splits, but whether a window is open is the application's,
/// so a closed panel would come back at the next start. The lines go in the library's own file
/// through a settings handler, the mechanism it uses for its windows and docks, so they are saved on
/// the same schedule and reset with it; a second file would have to be kept in step with one written
/// on a timer it does not know about.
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
/// One handler, type name <c>Abyss</c>, with one entry per section: the file gets <c>[Abyss][Panels]</c>
/// followed by that section's lines, in the format of the library's <c>[Window][Name]</c> entries. It
/// is registered before the file loads, the only time the library reads it.
/// </para>
/// <para>
/// <c>AddSettingsHandler</c> is internal API, declared in <c>imgui_internal.h</c>, like the dock
/// builder the editor already uses (<see cref="DockLayout"/>). The library copies the handler, so only
/// the name it points at must outlive the call. Nothing may be thrown through the library, as with
/// the viewport callbacks: each callback catches and keeps the first failure, which the runtime
/// rethrows from the managed call that started the read or write.
/// </para>
/// </remarks>
internal sealed unsafe class LayoutSections : IDisposable
{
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
        if (ImGui.GetCurrentContext() != IntPtr.Zero)
        {
            ImGuiNative.igMarkIniSettingsDirty_Nil();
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

        var handler = new ImGuiSettingsHandler
        {
            TypeName = (byte*)_typeName,
            TypeHash = ImGuiNative.igImHashStr((byte*)_typeName, 0, 0),
            ReadInitFn = (nint)(delegate* unmanaged[Cdecl]<nint, ImGuiSettingsHandler*, void>)&OnReadInit,
            ReadOpenFn = (nint)(delegate* unmanaged[Cdecl]<nint, ImGuiSettingsHandler*, byte*, void*>)&OnReadOpen,
            ReadLineFn = (nint)(delegate* unmanaged[Cdecl]<nint, ImGuiSettingsHandler*, void*, byte*, void>)&OnReadLine,
            ApplyAllFn = (nint)(delegate* unmanaged[Cdecl]<nint, ImGuiSettingsHandler*, void>)&OnApplyAll,
            WriteAllFn = (nint)(delegate* unmanaged[Cdecl]<nint, ImGuiSettingsHandler*, ImGuiTextBuffer*, void>)&OnWriteAll,
            UserData = (void*)GCHandle.ToIntPtr(_self),
        };

        ImGuiNative.igAddSettingsHandler(&handler);

        foreach (LayoutSection section in _sections)
        {
            section.Installed = true;
        }
    }

    private static LayoutSections? Of(ImGuiSettingsHandler* handler) =>
        handler == null || handler->UserData == null
            ? null
            : GCHandle.FromIntPtr((IntPtr)handler->UserData).Target as LayoutSections;

    private void Fail(Exception error) => _failure ??= ExceptionDispatchInfo.Capture(error);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnReadInit(IntPtr context, ImGuiSettingsHandler* handler)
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
    private static void* OnReadOpen(IntPtr context, ImGuiSettingsHandler* handler, byte* name)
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
    private static void OnReadLine(IntPtr context, ImGuiSettingsHandler* handler, void* entry, byte* line)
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
    private static void OnApplyAll(IntPtr context, ImGuiSettingsHandler* handler)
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
    private static void OnWriteAll(IntPtr context, ImGuiSettingsHandler* handler, ImGuiTextBuffer* buffer)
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

    private static void Append(ImGuiTextBuffer* buffer, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* start = bytes)
        {
            ImGuiNative.ImGuiTextBuffer_append(buffer, start, start + bytes.Length);
        }
    }

}
