using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>Where what the interface copies goes, and what it pastes comes from, as text.</summary>
/// <remarks>
/// Every copy and paste the interface makes goes through the one it is given
/// (<see cref="GuiOptions.Clipboard"/>): Control+C in a box being typed in, and whatever the editor
/// copies itself - a field's value, a line of the log.
/// </remarks>
public interface ITextClipboard
{
    /// <summary>The text held, or null for none; set, it takes the place of what was there.</summary>
    string? Text { get; set; }
}

/// <summary>A clipboard of the interface's own, which no other program sees.</summary>
/// <remarks>
/// What Dear ImGui keeps where it has no platform's to reach (Dear ImGui at <c>v1.93.1-docking</c>,
/// <c>imgui.cpp:22194-22209</c>); and what a test wants, which copies without taking the place of
/// whatever the person running it had copied.
/// </remarks>
public sealed class OwnClipboard : ITextClipboard
{
    /// <inheritdoc/>
    public string? Text { get; set; }
}

/// <summary>
/// The platform's clipboard, which every program sees: what is copied in the interface pastes in
/// any of them, and what they copied pastes here. See <see cref="SystemClipboard"/>.
/// </summary>
/// <remarks>
/// A clipboard the platform would not let be read or written - another program holding it open - is
/// said in the log and taken as none, rather than failing the frame a person pressed Control+V in.
/// </remarks>
public sealed class PlatformClipboard : ITextClipboard
{
    /// <summary>What a clipboard that would not be reached is said in the log as.</summary>
    public const string LogSource = "clipboard";

    /// <inheritdoc/>
    public string? Text
    {
        get
        {
            try
            {
                return SystemClipboard.Text;
            }
            catch (IOException refused)
            {
                Log.Write(LogSeverity.Warning, LogSource, $"nothing was pasted: {refused.Message}");
                return null;
            }
        }

        set
        {
            try
            {
                SystemClipboard.Text = value ?? string.Empty;
            }
            catch (IOException refused)
            {
                Log.Write(LogSeverity.Warning, LogSource, $"nothing was copied: {refused.Message}");
            }
        }
    }
}

/// <summary>The clipboard, as Dear ImGui is given one.</summary>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>The runtime whose clipboard the library's calls reach; one is current at a time, as a context is.</summary>
    private static GuiRuntime? s_clipboardOwner;

    private ITextClipboard _clipboard = new OwnClipboard();

    /// <summary>
    /// What the library last asked the clipboard for, as UTF-8, which it reads after the call that
    /// returned it and until the next.
    /// </summary>
    private byte* _pasted;
    private int _pastedCapacity;

    /// <summary>The clipboard the interface copies to and pastes from; see <see cref="GuiOptions.Clipboard"/>.</summary>
    public ITextClipboard Clipboard => _clipboard;

    /// <summary>
    /// Gives the library the clipboard in place of its own, for every platform alike: its own
    /// reaches Windows' clipboard, and macOS's only when it is built to, and is otherwise a buffer
    /// of its own (Dear ImGui at <c>v1.93.1-docking</c>, <c>imgui.cpp:22088-22139</c>,
    /// <c>:22140</c> and <c>:22194-22209</c>), so a copy on Linux reached nothing outside the
    /// editor.
    /// </summary>
    private void InstallClipboard(ITextClipboard clipboard)
    {
        _clipboard = clipboard;
        s_clipboardOwner = this;

        ImGuiPlatformIOPtr platform = ImGui.GetPlatformIO();
        platform.Platform_GetClipboardTextFn = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*>)&OnGetClipboardText;
        platform.Platform_SetClipboardTextFn = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, void>)&OnSetClipboardText;
    }

    private void RemoveClipboard()
    {
        if (ReferenceEquals(s_clipboardOwner, this))
        {
            s_clipboardOwner = null;
        }

        NativeMemory.Free(_pasted);
        _pasted = null;
        _pastedCapacity = 0;
    }

    /// <summary>The text the library pastes, and an empty one for none.</summary>
    /// <remarks>
    /// Empty rather than null: the library hands on what this returns as it is (Dear ImGui at
    /// <c>v1.93.1-docking</c>, <c>imgui.cpp:5454-5458</c>), and the binding's
    /// <c>ImGui.GetClipboardText</c> reads a null as a string and fails.
    /// </remarks>
    private byte* Pasted()
    {
        string text = _clipboard.Text ?? string.Empty;
        int needed = Encoding.UTF8.GetByteCount(text) + 1;
        if (needed > _pastedCapacity)
        {
            _pasted = (byte*)NativeMemory.Realloc(_pasted, (nuint)needed);
            _pastedCapacity = needed;
        }

        int written = Encoding.UTF8.GetBytes(text, new Span<byte>(_pasted, needed));
        _pasted[written] = 0;
        return _pasted;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte* OnGetClipboardText(IntPtr context)
    {
        try
        {
            return s_clipboardOwner is { } gui ? gui.Pasted() : s_nothing;
        }
        catch (Exception error)
        {
            ClipboardFailed(error);
            return s_nothing;
        }
    }

    /// <summary>An empty text, for when there is nothing to paste and nowhere to put one; see <see cref="Pasted"/>.</summary>
    private static readonly byte* s_nothing = (byte*)NativeMemory.AllocZeroed(1);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetClipboardText(IntPtr context, byte* text)
    {
        try
        {
            if (s_clipboardOwner is { } gui && text is not null)
            {
                gui._clipboard.Text = Marshal.PtrToStringUTF8((IntPtr)text) ?? string.Empty;
            }
        }
        catch (Exception error)
        {
            ClipboardFailed(error);
        }
    }

    /// <summary>Keeps what a clipboard call failed with for the next frame to throw, since it cannot go back through the library.</summary>
    private static void ClipboardFailed(Exception error)
    {
        if (s_clipboardOwner is { } gui)
        {
            gui._failure ??= ExceptionDispatchInfo.Capture(error);
        }
    }
}
