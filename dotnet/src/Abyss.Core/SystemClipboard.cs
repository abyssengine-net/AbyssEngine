using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The system clipboard, as text: what the editor or a game copies goes there for any program to
/// paste, and what other programs copied comes from there.
/// </summary>
/// <remarks>
/// It is the engine's, through Bevy's clipboard crate, since .NET has none except Windows Forms' and
/// WPF's on Windows; see <c>abyss_core::clipboard</c> for each platform. It is released automatically
/// when the program ends: on X11 copied data stays with the program and reaches the desktop's
/// clipboard manager only when the program releases it, so otherwise the last copy would be lost.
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
    /// The platform would not let the clipboard be read or written - another program has it open, or
    /// there is no clipboard to reach, as with no X server - and the message says what it said. A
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
