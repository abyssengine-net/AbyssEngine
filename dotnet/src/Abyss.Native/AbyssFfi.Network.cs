using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

/// <summary>What a game's network is doing, as the engine says it. Layout must match <c>abyss_ffi::AbyssNetState</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeNetState
{
    /// <summary>0 for nothing, 1 a server, 2 a player, 3 a host: a server with a player of its own.</summary>
    public uint Mode;

    /// <summary>The port a server listens on; 0 for a player.</summary>
    public uint Port;

    /// <summary>This player's own number: a host's, or a player's its server took; 0 for none.</summary>
    public ulong Player;

    /// <summary>How many players a server has, a host's own among them.</summary>
    public uint Players;

    /// <summary>Nothing: the record a whole number of eight bytes.</summary>
    public uint Reserved;
}

public static unsafe partial class AbyssFfi
{
    /// <summary>Serves on a port for a number of players, a host's own among them where it hosts, taking players of one protocol alone.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_serve(nint world, uint port, uint maxPlayers, ulong protocol, uint hosts);

    /// <summary>Joins the server at an address, a machine and a port, as a player of a protocol.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_join(nint world, string address, ulong protocol);

    /// <summary>Stops serving or playing, telling the other side.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_stop(nint world);

    /// <summary>Lets a player go from the server, telling it so.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_kick(nint world, ulong player);

    /// <summary>What the network is doing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_state(nint world, NativeNetState* state);

    /// <summary>Reads what arrived since the last frame, as one batch kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_receive(nint world, byte** outBytes, uint* outLength);

    /// <summary>Sends one batch of what the game sent this frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_send(nint world, byte* bytes, uint length);
}
