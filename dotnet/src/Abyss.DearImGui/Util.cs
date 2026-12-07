using System.Runtime.InteropServices;
using System.Text;

namespace Abyss.DearImGui;

/// <summary>Text into and out of the library, which takes UTF-8 ending in a zero.</summary>
internal static unsafe class Util
{
    /// <summary>The most bytes of text a call puts on the stack; longer text is put in memory of its own for the call.</summary>
    internal const int StackAllocationSizeLimit = 2048;

    /// <summary>The UTF-8 text at <paramref name="text"/>, up to its first zero.</summary>
    public static string StringFromPtr(byte* text)
    {
        int length = 0;
        while (text[length] != 0)
        {
            length++;
        }

        return Encoding.UTF8.GetString(text, length);
    }

    /// <summary>Memory of <paramref name="bytes"/> bytes of the process's, for text too long for the stack.</summary>
    internal static byte* Allocate(int bytes) => (byte*)Marshal.AllocHGlobal(bytes);

    /// <summary>Lets go of memory <see cref="Allocate"/> gave.</summary>
    internal static void Free(byte* memory) => Marshal.FreeHGlobal((nint)memory);

    /// <summary>Writes <paramref name="text"/> as UTF-8 to <paramref name="bytes"/>, which has room for <paramref name="room"/> bytes, and says how many it wrote.</summary>
    internal static int GetUtf8(ReadOnlySpan<char> text, byte* bytes, int room) => text.IsEmpty ? 0 : Encoding.UTF8.GetBytes(text, new Span<byte>(bytes, room));

    /// <summary>Writes <paramref name="text"/> as UTF-8 to <paramref name="bytes"/>, which has room for <paramref name="room"/> bytes, and says how many it wrote.</summary>
    internal static int GetUtf8(string text, byte* bytes, int room) => GetUtf8(text.AsSpan(), bytes, room);

    /// <summary>How many bytes <paramref name="text"/> takes as a format that prints it as it is: its UTF-8, each % twice.</summary>
    internal static int FormatByteCount(ReadOnlySpan<char> text) => Encoding.UTF8.GetByteCount(text) + text.Count('%');

    /// <inheritdoc cref="FormatByteCount(ReadOnlySpan{char})"/>
    internal static int FormatByteCount(string text) => FormatByteCount(text.AsSpan());

    /// <summary>
    /// Writes <paramref name="text"/> as UTF-8 to <paramref name="bytes"/>, which has room for <paramref name="room"/>
    /// bytes, as a format that prints it as it is: each % twice, so C's printf reads no argument nobody passed. The
    /// calls that take a format are declared without C's <c>...</c>, which .NET's imports cannot pass and which an
    /// Apple Silicon Mac passes on the stack, not where a call of fixed arguments puts them.
    /// </summary>
    /// <remarks>% is one byte in UTF-8 and is never part of another character's bytes, so the bytes are spread from the end, each moved once.</remarks>
    internal static int GetFormatUtf8(ReadOnlySpan<char> text, byte* bytes, int room)
    {
        int percents = text.Count('%');
        int written = GetUtf8(text, bytes, room - percents);
        int to = written + percents;
        for (int from = written - 1; from >= 0 && to > from + 1; from--)
        {
            byte at = bytes[from];
            bytes[--to] = at;
            if (at == (byte)'%')
            {
                bytes[--to] = at;
            }
        }

        return written + percents;
    }

    /// <inheritdoc cref="GetFormatUtf8(ReadOnlySpan{char}, byte*, int)"/>
    internal static int GetFormatUtf8(string text, byte* bytes, int room) => GetFormatUtf8(text.AsSpan(), bytes, room);
}
