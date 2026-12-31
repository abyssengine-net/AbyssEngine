using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The system's trash: the Recycle Bin on Windows, the Trash elsewhere. What the editor deletes goes
/// there instead of being deleted permanently.
/// </summary>
/// <remarks>
/// It is the engine's, since .NET has none (a file is either deleted or not). The engine asks the
/// system as its own file manager does, so the file can be restored from there; see
/// <c>abyss_core::recycle</c> for each platform. It waits for the system, which takes a while for a
/// folder of thousands of files, on a thread the engine starts for the call, and the caller waits
/// too.
/// </remarks>
internal static class Trash
{
    /// <summary>What the platform calls its trash, as its file manager shows it.</summary>
    public static string Name => OperatingSystem.IsWindows() ? "Recycle Bin" : "Trash";

    /// <summary>Moves a file or a folder, and everything in it, to the platform's trash.</summary>
    /// <param name="path">A whole path; a relative one is refused rather than guessed at.</param>
    /// <exception cref="IOException">
    /// Nothing is there, or the platform refused - a file another program has open, a drive with no
    /// trash whose warning was answered no. Nothing was deleted, and the message says why.
    /// </exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static unsafe void Put(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        World.CheckAbi();

        byte[] bytes = Encoding.UTF8.GetBytes(path);
        int status;

        fixed (byte* start = bytes)
        {
            status = AbyssFfi.abyss_trash_put(start, (uint)bytes.Length);
        }

        if (status != AbyssStatus.Ok)
        {
            throw new IOException(AbyssFfi.LastErrorMessage());
        }
    }
}
