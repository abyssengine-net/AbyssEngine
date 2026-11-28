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
}
