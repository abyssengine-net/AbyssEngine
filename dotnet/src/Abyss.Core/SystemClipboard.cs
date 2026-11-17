using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The platform's clipboard, as text: what the editor or a game copies goes there, where any other
/// program can paste it, and what another program copied comes from there.
/// </summary>
/// <remarks>
/// <para>
/// <b>The engine's</b>, through Bevy's clipboard crate, because .NET has none but the ones Windows
/// Forms and WPF keep for Windows; see <c>abyss_core::clipboard</c> for how it reaches each
/// platform's.
/// </para>
/// <para>
/// <b>Let go of as the program ends</b>, without being asked: on X11 what a program copied stays
/// with it, and is handed to the desktop's clipboard manager only when the program lets go, so
/// otherwise what was copied last would go with it.
/// </para>
/// </remarks>
public static class SystemClipboard
{
    /// <summary>How much a read asks for at first; a longer text is asked for again, whole.</summary>
    private const int FirstRead = 1024;

    /// <summary>Whether the end of the program lets go of the clipboard: once it has been reached.</summary>
    private static int _releasedAtExit;

    /// <summary>
    /// The text on the clipboard, or null when it holds none: nothing, or something that is not
    /// text, as an image is. Set, it takes the place of whatever was there.
    /// </summary>
    /// <exception cref="IOException">
    /// The platform would not let the clipboard be read or written — another program has it open, or
    /// there is no clipboard to reach, as with no X server — and the message says what it said. A
    /// text that was not written leaves what was there.
    /// </exception>
    /// <exception cref="ArgumentNullException">Set to null, which is not a text.</exception>
    public static string? Text
    {
        get => Read();
        set => Write(value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>
    /// Checks the engine is the one these bindings were written for, and the first time, has the
    /// end of the program let go of the clipboard.
    /// </summary>
    private static void Reach()
    {
        World.CheckAbi();

        if (Interlocked.Exchange(ref _releasedAtExit, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => AbyssFfi.abyss_clipboard_release();
        }
    }

    private static unsafe string? Read()
    {
        Reach();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(FirstRead);

        try
        {
            while (true)
            {
                uint written;
                uint found;
                int status;

                fixed (byte* start = buffer)
                {
                    status = AbyssFfi.abyss_clipboard_text(start, (uint)buffer.Length, &written, &found);
                }

                Check(status, nameof(AbyssFfi.abyss_clipboard_text));

                if (found == 0)
                {
                    return null;
                }

                if (written <= buffer.Length)
                {
                    return Encoding.UTF8.GetString(buffer, 0, (int)written - 1);
                }

                // Longer than the buffer, so nothing was copied: ask again with one that holds it.
                // Another program may have copied something else meanwhile, and the next answer
                // says how long that is.
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = ArrayPool<byte>.Shared.Rent((int)written);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static unsafe void Write(string text)
    {
        Reach();

        // A lone surrogate becomes a replacement character rather than bytes that are not UTF-8,
        // which the engine would refuse.
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        int status;

        fixed (byte* start = bytes)
        {
            status = AbyssFfi.abyss_clipboard_set_text(start, (uint)bytes.Length);
        }

        Check(status, nameof(AbyssFfi.abyss_clipboard_set_text));
    }

    private static void Check(int status, string call)
    {
        if (status == AbyssStatus.ClipboardRefused)
        {
            throw new IOException(AbyssFfi.LastErrorMessage());
        }

        AbyssFfi.ThrowIfFailed(status, call);
    }
}
