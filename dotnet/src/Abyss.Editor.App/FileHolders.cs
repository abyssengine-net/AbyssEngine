using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>
/// Which programs have a file open, as the platform says: what a package that would not be removed
/// is said with, so whoever removed it knows what to close.
/// </summary>
/// <remarks>
/// <b>Windows' Restart Manager</b>, which is how an installer asks the same: a session the file is
/// registered with, asked for every process that has it open, by the name the program gives
/// itself. It knows files and not folders, and nothing on another platform, where a file open in
/// a program does not stop it being deleted; for those it says nothing, and the file is named
/// alone.
/// </remarks>
internal static unsafe partial class FileHolders
{
    private const int MoreData = 234;

    /// <summary>The programs that have <paramref name="path"/> open, each once; none where the platform cannot say.</summary>
    public static IReadOnlyList<string> Of(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return [];
        }

        char* key = stackalloc char[33];
        if (RmStartSession(out uint session, 0, key) != 0)
        {
            return [];
        }

        try
        {
            fixed (char* name = Path.GetFullPath(path))
            {
                char* names = name;
                if (RmRegisterResources(session, 1, &names, 0, null, 0, null) != 0)
                {
                    return [];
                }
            }

            uint count = 0;
            if (RmGetList(session, out uint needed, ref count, null, out _) != MoreData || needed == 0)
            {
                return [];
            }

            // Asked again with room for them; one that opened it since is not said.
            var found = new ProcessInfo[needed];
            count = needed;
            List<string> holders = [];
            fixed (ProcessInfo* infos = found)
            {
                if (RmGetList(session, out _, ref count, infos, out _) != 0)
                {
                    return [];
                }

                for (int index = 0; index < count; index++)
                {
                    string app = new(infos[index].AppName);
                    holders.Add(app.Length > 0 ? app : $"process {infos[index].ProcessId}");
                }
            }

            return [.. holders.Distinct(StringComparer.Ordinal)];
        }
        finally
        {
            _ = RmEndSession(session);
        }
    }

    /// <summary>One process as the Restart Manager says it: <c>RM_PROCESS_INFO</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public int ProcessId;
        public uint StartedLow;
        public uint StartedHigh;
        public fixed char AppName[256];
        public fixed char ServiceName[64];
        public int ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        public int Restartable;
    }

    [LibraryImport("rstrtmgr.dll")]
    private static partial int RmStartSession(out uint session, uint flags, char* key);

    [LibraryImport("rstrtmgr.dll")]
    private static partial int RmRegisterResources(uint session, uint files, char** names, uint applications, void* processes, uint services, char** serviceNames);

    [LibraryImport("rstrtmgr.dll")]
    private static partial int RmGetList(uint session, out uint needed, ref uint count, ProcessInfo* processes, out uint reasons);

    [LibraryImport("rstrtmgr.dll")]
    private static partial int RmEndSession(uint session);
}
