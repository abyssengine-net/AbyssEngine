using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Abyss.DearImGui;

/// <summary>
/// The binding's calls written by hand: the text fields, whose buffer is the caller's, given as a
/// <c>string</c> and its longest length; a text's size from a part of it; and the overloads of a
/// window, a menu item and a modal popup without what C++ gives a default to before what it does
/// not. Their names and overloads are those ImGui.NET had (its ImGui.Manual.cs at 1.91.6.1).
/// </summary>
public static unsafe partial class ImGui
{
    /// <summary>A text field editing <paramref name="input"/>, at most <paramref name="maxLength"/> bytes of UTF-8 long; true when it changed or, with <see cref="ImGuiInputTextFlags.EnterReturnsTrue"/>, Enter was pressed.</summary>
    public static bool InputText(string label, ref string input, uint maxLength) =>
        InputText(label, ref input, maxLength, 0, null, 0);

    /// <inheritdoc cref="InputText(string, ref string, uint)"/>
    public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags) =>
        InputText(label, ref input, maxLength, flags, null, 0);

    /// <inheritdoc cref="InputText(string, ref string, uint)"/>
    public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) =>
        InputText(label, ref input, maxLength, flags, callback, 0);

    /// <inheritdoc cref="InputText(string, ref string, uint)"/>
    public static bool InputText(string label, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint user_data) =>
        Edit(label, null, ref input, maxLength, flags, callback, user_data, null);

    /// <summary>A text field of several lines editing <paramref name="input"/>, <paramref name="size"/> big, at most <paramref name="maxLength"/> bytes of UTF-8 long.</summary>
    public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size) =>
        InputTextMultiline(label, ref input, maxLength, size, 0, null, 0);

    /// <inheritdoc cref="InputTextMultiline(string, ref string, uint, Vector2)"/>
    public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size, ImGuiInputTextFlags flags) =>
        InputTextMultiline(label, ref input, maxLength, size, flags, null, 0);

    /// <inheritdoc cref="InputTextMultiline(string, ref string, uint, Vector2)"/>
    public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) =>
        InputTextMultiline(label, ref input, maxLength, size, flags, callback, 0);

    /// <inheritdoc cref="InputTextMultiline(string, ref string, uint, Vector2)"/>
    public static bool InputTextMultiline(string label, ref string input, uint maxLength, Vector2 size, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint user_data) =>
        Edit(label, null, ref input, maxLength, flags, callback, user_data, size);

    /// <summary>A text field editing <paramref name="input"/>, showing <paramref name="hint"/> while it is empty, at most <paramref name="maxLength"/> bytes of UTF-8 long.</summary>
    public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength) =>
        InputTextWithHint(label, hint, ref input, maxLength, 0, null, 0);

    /// <inheritdoc cref="InputTextWithHint(string, string, ref string, uint)"/>
    public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength, ImGuiInputTextFlags flags) =>
        InputTextWithHint(label, hint, ref input, maxLength, flags, null, 0);

    /// <inheritdoc cref="InputTextWithHint(string, string, ref string, uint)"/>
    public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) =>
        InputTextWithHint(label, hint, ref input, maxLength, flags, callback, 0);

    /// <inheritdoc cref="InputTextWithHint(string, string, ref string, uint)"/>
    public static bool InputTextWithHint(string label, string hint, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint user_data) =>
        Edit(label, hint, ref input, maxLength, flags, callback, user_data, null);

    /// <summary>A text field editing the caller's own buffer of UTF-8 ending in a zero, <paramref name="buf_size"/> bytes long with the zero.</summary>
    public static bool InputText(string label, byte[] buf, uint buf_size) => InputText(label, buf, buf_size, 0, null, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, byte[] buf, uint buf_size, ImGuiInputTextFlags flags) => InputText(label, buf, buf_size, flags, null, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, byte[] buf, uint buf_size, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) =>
        InputText(label, buf, buf_size, flags, callback, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, byte[] buf, uint buf_size, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint user_data)
    {
        fixed (byte* buffer = buf)
        {
            return InputText(label, (nint)buffer, buf_size, flags, callback, user_data);
        }
    }

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, nint buf, uint buf_size) => InputText(label, buf, buf_size, 0, null, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, nint buf, uint buf_size, ImGuiInputTextFlags flags) => InputText(label, buf, buf_size, flags, null, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, nint buf, uint buf_size, ImGuiInputTextFlags flags, ImGuiInputTextCallback callback) =>
        InputText(label, buf, buf_size, flags, callback, 0);

    /// <inheritdoc cref="InputText(string, byte[], uint)"/>
    public static bool InputText(string label, nint buf, uint buf_size, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint user_data)
    {
        using Utf8 text = new(label);
        nint call = callback is null ? 0 : Marshal.GetFunctionPointerForDelegate(callback);
        bool changed = ImGuiNative.igInputText(text.Bytes, (byte*)buf, buf_size, flags, call, (void*)user_data) != 0;
        GC.KeepAlive(callback);
        return changed;
    }

    /// <summary>How big <paramref name="text"/> is drawn from its character at <paramref name="start"/> to its end.</summary>
    public static Vector2 CalcTextSize(string text, int start) => CalcTextSizeOf(text, start);

    /// <summary>How big <paramref name="text"/> is drawn wrapped at <paramref name="wrapWidth"/>.</summary>
    public static Vector2 CalcTextSize(string text, float wrapWidth) => CalcTextSizeOf(text, wrapWidth: wrapWidth);

    /// <summary>How big <paramref name="length"/> characters of <paramref name="text"/> from <paramref name="start"/> are drawn.</summary>
    public static Vector2 CalcTextSize(string text, int start, int length) => CalcTextSizeOf(text, start, length);

    /// <summary>How big <paramref name="text"/> is drawn from <paramref name="start"/>, without what follows a <c>##</c> if <paramref name="hideTextAfterDoubleHash"/>.</summary>
    public static Vector2 CalcTextSize(string text, int start, bool hideTextAfterDoubleHash) => CalcTextSizeOf(text, start, hideTextAfterDoubleHash: hideTextAfterDoubleHash);

    /// <summary>How big <paramref name="text"/> is drawn from <paramref name="start"/>, wrapped at <paramref name="wrapWidth"/>.</summary>
    public static Vector2 CalcTextSize(string text, int start, float wrapWidth) => CalcTextSizeOf(text, start, wrapWidth: wrapWidth);

    /// <summary>How big <paramref name="length"/> characters of <paramref name="text"/> from <paramref name="start"/> are drawn, without what follows a <c>##</c> if <paramref name="hideTextAfterDoubleHash"/>.</summary>
    public static Vector2 CalcTextSize(string text, int start, int length, bool hideTextAfterDoubleHash) => CalcTextSizeOf(text, start, length, hideTextAfterDoubleHash);

    /// <summary>How big <paramref name="length"/> characters of <paramref name="text"/> from <paramref name="start"/> are drawn, wrapped at <paramref name="wrapWidth"/>.</summary>
    public static Vector2 CalcTextSize(string text, int start, int length, float wrapWidth) => CalcTextSizeOf(text, start, length, wrapWidth: wrapWidth);

    /// <summary>How big <paramref name="length"/> characters of <paramref name="text"/> from <paramref name="start"/> are drawn, as the two overloads before say.</summary>
    public static Vector2 CalcTextSize(string text, int start, int length, bool hideTextAfterDoubleHash, float wrapWidth) =>
        CalcTextSizeOf(text, start, length, hideTextAfterDoubleHash, wrapWidth);

    private static Vector2 CalcTextSizeOf(string text, int start = 0, int? length = null, bool hideTextAfterDoubleHash = false, float wrapWidth = -1.0f) =>
        CalcTextSize(text.Substring(start, length ?? (text.Length - start)), hideTextAfterDoubleHash, wrapWidth);

    /// <summary>A window with no close button, as C++'s <c>Begin(name, nullptr, flags)</c>.</summary>
    public static bool Begin(string name, ImGuiWindowFlags flags)
    {
        using Utf8 text = new(name);
        return ImGuiNative.igBegin(text.Bytes, null, flags) != 0;
    }

    /// <summary>A menu item with no shortcut and no tick, enabled or not.</summary>
    public static bool MenuItem(string label, bool enabled) => MenuItem(label, string.Empty, false, enabled);

    /// <summary>A modal popup with no close button, as C++'s <c>BeginPopupModal(name, nullptr, flags)</c>.</summary>
    public static bool BeginPopupModal(string name, ImGuiWindowFlags flags)
    {
        using Utf8 text = new(name);
        return ImGuiNative.igBeginPopupModal(text.Bytes, null, flags) != 0;
    }

    private static bool Edit(string label, string? hint, ref string input, uint maxLength, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback, nint userData, Vector2? size)
    {
        using Utf8 labelText = new(label);
        using Utf8 hintText = new(hint);

        // As long as the longest text asked for, or the text given if that is longer, with its zero; and
        // a copy of it as given, to tell whether the field changed it.
        int given = Encoding.UTF8.GetByteCount(input);
        int room = Math.Max((int)maxLength + 1, given + 1);
        byte* buffer = (byte*)NativeMemory.AllocZeroed((nuint)room * 2);
        byte* before = buffer + room;
        try
        {
            Util.GetUtf8(input, buffer, room);
            new Span<byte>(buffer, room).CopyTo(new Span<byte>(before, room));
            nint call = callback is null ? 0 : Marshal.GetFunctionPointerForDelegate(callback);
            byte result = size is Vector2 box
                ? ImGuiNative.igInputTextMultiline(labelText.Bytes, buffer, (nuint)room, box, flags, call, (void*)userData)
                : hint is null
                    ? ImGuiNative.igInputText(labelText.Bytes, buffer, (nuint)room, flags, call, (void*)userData)
                    : ImGuiNative.igInputTextWithHint(labelText.Bytes, hintText.Bytes, buffer, (nuint)room, flags, call, (void*)userData);
            GC.KeepAlive(callback);
            if (!new Span<byte>(before, room).SequenceEqual(new Span<byte>(buffer, room)))
            {
                input = Util.StringFromPtr(buffer);
            }

            return result != 0;
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    /// <summary>Text as UTF-8 ending in a zero for one call, in memory of its own; none for no text.</summary>
    private readonly ref struct Utf8
    {
        public Utf8(string? text)
        {
            if (text is null)
            {
                Bytes = null;
                return;
            }

            int length = Encoding.UTF8.GetByteCount(text);
            Bytes = (byte*)NativeMemory.Alloc((nuint)length + 1);
            Bytes[Util.GetUtf8(text, Bytes, length)] = 0;
        }

        public byte* Bytes { get; }

        public void Dispose() => NativeMemory.Free(Bytes);
    }
}
