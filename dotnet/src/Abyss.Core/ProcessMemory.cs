using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>How much memory the game's process takes, as its platform counts it, for the Profiler.</summary>
internal static unsafe partial class ProcessMemory
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    /// <summary><c>TASK_VM_INFO</c>, the flavor of <c>task_info</c> that answers with a <c>task_vm_info</c>.</summary>
    private const int TaskVmInfo = 22;

    /// <summary>
    /// Where <c>phys_footprint</c> lies in a <c>task_vm_info</c>, in bytes: after nineteen fields, its first revision's
    /// (the SDK's <c>mach/task_info.h</c>), which are 8 bytes each but for two of 4.
    /// </summary>
    private const int FootprintAt = 144;

    /// <summary>
    /// The process's memory in bytes: on iOS its footprint (<see cref="Footprint"/>), as .NET's
    /// <see cref="Environment.WorkingSet"/> is 0 there; elsewhere that working set; 0 on a page, which has no count of
    /// its memory.
    /// </summary>
    public static long Bytes => Browser.IsHost ? 0 : IOS.IsHost ? Footprint() : Environment.WorkingSet;

    /// <summary>
    /// The process's physical footprint, from mach's <c>task_info</c>: the memory iOS counts against the game, and ends
    /// it for when it takes too much, which Xcode's memory gauge shows. Read on any Apple platform; 0 where mach does
    /// not answer.
    /// </summary>
    internal static long Footprint()
    {
        // Room to spare: task_vm_info is under a hundred natural_t long at its seventh revision, and the kernel fills
        // no more than it has, saying how much in count.
        const int Room = 128;
        uint* info = stackalloc uint[Room];
        uint count = Room;
        uint task = (uint)Marshal.ReadInt32(NativeLibrary.GetExport(NativeLibrary.Load(LibSystem), "mach_task_self_"));
        if (TaskInfo(task, TaskVmInfo, info, &count) != 0 || count * sizeof(uint) < FootprintAt + sizeof(ulong))
        {
            return 0;
        }

        return (long)*(ulong*)((byte*)info + FootprintAt);
    }

    [LibraryImport(LibSystem, EntryPoint = "task_info")]
    private static partial int TaskInfo(uint task, int flavor, uint* info, uint* count);
}
