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

    /// <summary>What a server's relay is doing for it, as <c>NetRelayStatus</c> numbers it; 0 for none.</summary>
    public uint Relay;
}

/// <summary>How a connection is doing, as the engine measures it; all zero for none. Layout must match <c>abyss_ffi::AbyssNetStats</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeNetStats
{
    /// <summary>Seconds from a packet sent to its being answered, smoothed.</summary>
    public float RoundTrip;

    /// <summary>The share of packets lost, 0 to 1.</summary>
    public float PacketLoss;

    /// <summary>Bytes sent a second, lately.</summary>
    public float SentPerSecond;

    /// <summary>Bytes received a second, lately.</summary>
    public float ReceivedPerSecond;

    /// <summary>How many times the player put right the copies it predicts, over the last second.</summary>
    public uint Corrections;
}

public static unsafe partial class AbyssFfi
{
    /// <summary><see cref="abyss_net_serve"/>'s <c>how</c>: a host's own player plays on it.</summary>
    public const uint NetHosts = 1;

    /// <summary><see cref="abyss_net_serve"/>'s <c>how</c>: it serves on this computer's own address alone, which a firewall asks nothing of.</summary>
    public const uint NetHereOnly = 2;

    /// <summary><see cref="abyss_net_serve"/>'s <c>how</c>: it hosts through a relay too, whose code its players join by.</summary>
    public const uint NetRelays = 4;

    /// <summary>
    /// Serves on a port for a number of players, a host's own among them and on this computer alone as <c>how</c> says
    /// (<see cref="NetHosts"/>, <see cref="NetHereOnly"/>), taking players of one protocol alone, and only those with a
    /// connect token made with a key where there is one; through the relay at an address too where <c>how</c> has
    /// <see cref="NetRelays"/>, the engine's own for null or empty, as a game of the online project whose UUID's 16 bytes,
    /// in the order it is written, are at <c>project</c>; of none for null.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_serve(nint world, uint port, uint maxPlayers, ulong protocol, uint how, byte* key, uint keyLength, string? relay, byte* project);

    /// <summary>Joins the server at an address, a machine and a port, as a player of a protocol, with a connect token where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_join(nint world, string address, ulong protocol, byte* token, uint tokenLength);

    /// <summary>Joins the game of a code through the relay at an address, the engine's own for null or empty, as a player of a protocol, with a connect token where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_join_code(nint world, string code, string? relay, ulong protocol, byte* token, uint tokenLength);

    /// <summary>How long a connect token is, in bytes: <c>abyss_core::net::TOKEN_BYTES</c>.</summary>
    public const int NetTokenLength = 446;

    /// <summary>Makes a connect token for a server with a key, for an account, carrying data, good until a time in seconds since 1970, into a place <see cref="NetTokenLength"/> long.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_make_token(byte* key, uint keyLength, ulong account, byte* data, uint dataLength, ulong expires, byte* output, uint outputLength);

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

    /// <summary>How a connection is doing: a server's to a player, or a player's to its server, whatever the player is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_stats(nint world, ulong player, NativeNetStats* stats);

    /// <summary>Reads what arrived since the last frame, as one batch kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_receive(nint world, byte** outBytes, uint* outLength);

    /// <summary>Sends one batch of what the game sent this frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_send(nint world, byte* bytes, uint length);

    /// <summary>Copies a component of each networked entity from a server to its players, under a key the same in every copy of the game, its fields naming an entity at the offsets given, to the player that predicts an entity alone where prediction only is not 0; with a key of 0, no longer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_replicate(nint world, uint component, ulong key, uint* entities, uint entitiesLength, byte predictionOnly);

    /// <summary>Makes a component an input, a player's controls, under a key the same in every copy of the game, its fields naming an entity at the offsets given; with a key of 0, no longer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_input_kind(nint world, uint component, ulong key, uint* entities, uint entitiesLength);

    /// <summary>Commits a fixed step's inputs into the entities this player controls: once a step, after the input systems.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_commit_inputs(nint world, ulong step, byte* bytes, uint length);

    /// <summary>Begins a fixed step, before the input systems, and gives the steps a replay is to run again: the first, and how many, none for no replay.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_step_begin(nint world, ulong step, ulong* first, ulong* count);

    /// <summary>Writes the inputs a step was taken with into the copies a player predicts, as a replay takes the step again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_replay_inputs(nint world, ulong step);

    /// <summary>Ends a fixed step, or a replay's of it, after the fixed systems.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_step_taken(nint world, ulong step);

    /// <summary>Ends a replay, after its last step, and gives the stand-ins it did not spawn again, to despawn: valid until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_replay_end(nint world, ulong** entities, uint* count);

    /// <summary>What a predicted system's spawn of a prefab's instance, by the prefab's identity's two halves, for a player does here: 0 nothing, 1 make it and say which entity, 2 a replay spawns again the stand-in given.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_spawn(nint world, ulong low, ulong high, ulong owner, uint* what, ulong* entity);

    /// <summary>Says which entity was made for the last spawn <see cref="abyss_net_spawn"/> said to make: the instance's top.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_spawn_made(nint world, ulong entity);

    /// <summary>Marks an entity just built as an instance of a prefab, by the prefab's identity's two halves, as one a server copies where its top is networked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_instance_built(nint world, ulong entity, ulong low, ulong high);

    /// <summary>Says which entity a player made for an entity of its server's, which a spawn entry asked for.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_bind(nint world, ulong id, ulong entity);

    /// <summary>Makes the network worse than it is, on purpose: each datagram sent held a delay, in seconds, and a share of them lost.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_simulate(nint world, float delay, float loss);

    /// <summary>Gives a server's entity to a player.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_own(nint world, ulong entity, ulong owner);

    /// <summary>Where a player saw the server's entities as it set its inputs for the step last begun, kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_seen_by(nint world, ulong player, byte** outBytes, uint* outLength);

    /// <summary>How far back, in seconds, a server checks where its players saw its entities.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_net_rewind_limit(nint world, float seconds);
}
