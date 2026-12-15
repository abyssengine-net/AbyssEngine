using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>The version of the colliders' contract the engine reads.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint abyss_colliders_version();

    /// <summary>Registers a physics package's colliders for particles and cameras to meet, in place of one with the same id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_colliders_register(nint world, byte* id, uint idLen, byte* name, uint nameLen, uint flat, uint version, nint cast, nint context);

    /// <summary>Unregisters a provider of colliders by its id; writes whether there was one, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_colliders_unregister(nint world, byte* id, uint idLen, uint* outFound);

    /// <summary>Writes the providers of colliders registered as JSON: an array of <c>{"id", "name", "flat"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_colliders(nint world, byte* output, uint capacity, uint* written);
}
