using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a message is delivered.</summary>
public enum NetChannel : byte
{
    /// <summary>Maybe, and in any order: what is sent again and again anyway, such as where something is.</summary>
    Unreliable = 0,

    /// <summary>Surely, in any order: what must arrive, alone, such as a pickup taken.</summary>
    Reliable = 1,

    /// <summary>Surely, and in the order sent: what must arrive and builds on what came before, such as a chat line.</summary>
    ReliableOrdered = 2,
}

/// <summary>
/// Marks a struct as a message the game sends over the network: the build makes it one
/// (<see cref="INetMessage"/>), so it can be sent with <see cref="NetServer.Send{T}"/> and
/// <see cref="NetClient.Send{T}"/> and read with their <c>Received</c>.
/// </summary>
/// <remarks>
/// The struct is to be <c>partial</c> and hold only numbers, <c>bool</c>s, vectors, enums, fixed texts and structs of
/// them. It crosses as its bytes, so a field the build warns holds a number of this running copy of the game alone (a
/// <see cref="ProcessLocalAttribute"/> one, such as an <see cref="EntityRef"/>) reads as something else on the other side.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class NetMessageAttribute : Attribute
{
    /// <summary>How it is delivered: surely and in order unless it says.</summary>
    public NetChannel Channel { get; set; } = NetChannel.ReliableOrdered;
}

/// <summary>A message the game sends over the network: what the build makes of a struct marked <see cref="NetMessageAttribute"/>.</summary>
public interface INetMessage
{
    /// <summary>The message's number, the same in every copy of the game: made of its type's full name.</summary>
    static abstract ulong NetMessageId { get; }

    /// <summary>How it is delivered.</summary>
    static abstract NetChannel NetMessageChannel { get; }
}

/// <summary>A player, by the server's number for it: the same on the server and on every player's machine.</summary>
/// <param name="Id">The server's number for the player; 0 for none.</param>
public readonly record struct NetPlayer(ulong Id)
{
    /// <summary>No player.</summary>
    public static NetPlayer None => default;

    /// <summary>Whether it names no player.</summary>
    public bool IsNone => Id == 0;
}

/// <summary>Why a player left a server, or a player's connection to it ended.</summary>
public enum NetLeaveReason : byte
{
    /// <summary>It has not.</summary>
    None = 0,

    /// <summary>The player left: quit, or stopped.</summary>
    Left = 1,

    /// <summary>The server let the player go: kicked, or the server stopped.</summary>
    Kicked = 2,

    /// <summary>Nothing came from the other side for ten seconds: gone without a word, or never answered.</summary>
    TimedOut = 3,

    /// <summary>The server had no room for another player.</summary>
    ServerFull = 4,

    /// <summary>The server plays another version of the game.</summary>
    OtherVersion = 5,

    /// <summary>The connection failed: what came could not be read.</summary>
    Failed = 6,
}

/// <summary>A player who left a server this frame, and why.</summary>
/// <param name="Player">Who.</param>
/// <param name="Reason">Why.</param>
public readonly record struct NetLeft(NetPlayer Player, NetLeaveReason Reason);

/// <summary>A message a server received, and the player who sent it.</summary>
/// <typeparam name="T">The message.</typeparam>
/// <param name="From">The player who sent it.</param>
/// <param name="Message">What they sent.</param>
public readonly record struct Received<T>(NetPlayer From, T Message)
    where T : unmanaged, INetMessage;

/// <summary>
/// The game's network: a server, a player of one, or both at once (a host, who plays on its own server); from
/// <see cref="World.Network"/>.
/// </summary>
/// <remarks>
/// <para>
/// Start it with <see cref="Host"/>, <see cref="Serve"/> or <see cref="Join"/>, from a menu's button or a plugin; it
/// stops with <see cref="Stop"/>, and as the game ends. Then each frame, before the game's systems, it reads what
/// arrived, and after them it sends what they sent: <see cref="Server"/> is the server's side, and <see cref="Client"/>
/// a player's. A host has both, and what its own player and its server send each other never crosses the network.
/// </para>
/// <para>
/// What arrived is the frame's: read it with <c>Received</c> in a frame's system, as it is gone the frame after. A
/// player of another version of the game - another Product, Version or engine - is refused.
/// </para>
/// </remarks>
public sealed unsafe class GameNetwork
{
    /// <summary>The port a game serves on, and joins at, where it says none.</summary>
    public const int DefaultPort = 7777;

    // A batch's kinds, as abyss_core::net numbers them.
    internal const byte ToServer = 1;
    internal const byte ToClient = 2;
    private const byte JoinedKind = 3;
    private const byte LeftKind = 4;
    private const byte ConnectedKind = 5;
    private const byte DisconnectedKind = 6;
    internal const byte ToPlayer = 7;
    internal const byte ToAll = 8;

    private readonly World _world;
    private readonly List<NetPlayer> _players = [];
    private readonly List<NetPlayer> _joined = [];
    private readonly List<NetLeft> _left = [];
    private byte[] _received = new byte[4096];
    private int _receivedLength;
    private byte[] _outgoing = new byte[4096];
    private int _outgoingLength;
    private uint _mode;

    internal GameNetwork(World world)
    {
        _world = world;
        Server = new NetServer(this);
        Client = new NetClient(this);
    }

    /// <summary>The server's side: its players, and what they sent. Only while it serves (<see cref="IsServer"/>).</summary>
    public NetServer Server { get; }

    /// <summary>A player's side: its connection, and what the server sent. Only while it plays (<see cref="IsClient"/>).</summary>
    public NetClient Client { get; }

    /// <summary>Whether it serves: with <see cref="Serve"/>, or as a host.</summary>
    public bool IsServer => _mode is 1 or 3;

    /// <summary>Whether it plays: on a server elsewhere with <see cref="Join"/>, or as a host.</summary>
    public bool IsClient => _mode is 2 or 3;

    /// <summary>Whether it serves and plays at once: started with <see cref="Host"/>.</summary>
    public bool IsHost => _mode == 3;

    /// <summary>Whether it is doing anything.</summary>
    public bool IsActive => _mode != 0;

    /// <summary>The port it serves on: the one the system picked where it was asked for port 0; 0 when it does not serve.</summary>
    public int Port { get; private set; }

    /// <summary>
    /// The number a player and its server agree on to play together, made of the game's Product, its Version and the
    /// engine's version: a player whose number differs is refused.
    /// </summary>
    public ulong Protocol => Fnv1a($"{_world.Application.Product}\n{_world.Application.Version}\n{AbyssFfi.ExpectedAbiVersion}");

    /// <summary>
    /// Serves on <paramref name="port"/> and plays on it too: a host, its own player one of <paramref name="maxPlayers"/>.
    /// What it did before is stopped first.
    /// </summary>
    /// <param name="port">The port, on every network of this machine: <see cref="DefaultPort"/> unless it says; 0 for one the system picks.</param>
    /// <param name="maxPlayers">How many players at most, its own among them.</param>
    /// <exception cref="ArgumentOutOfRangeException">A port outside 0 to 65535, or no room for a player.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where the port is another program's.</exception>
    public void Host(int port = DefaultPort, int maxPlayers = 8) => Start(port, maxPlayers, hosts: true);

    /// <summary>
    /// Serves on <paramref name="port"/> for <paramref name="maxPlayers"/>, playing none of its own: a dedicated server.
    /// What it did before is stopped first.
    /// </summary>
    /// <param name="port">The port, on every network of this machine: <see cref="DefaultPort"/> unless it says; 0 for one the system picks.</param>
    /// <param name="maxPlayers">How many players at most.</param>
    /// <exception cref="ArgumentOutOfRangeException">A port outside 0 to 65535, or no room for a player.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where the port is another program's.</exception>
    public void Serve(int port = DefaultPort, int maxPlayers = 8) => Start(port, maxPlayers, hosts: false);

    /// <summary>
    /// Joins the server at <paramref name="address"/> as a player: <see cref="NetClient.IsConnected"/> once it takes the
    /// player, <see cref="NetClient.JustDisconnected"/> where it refuses. What it did before is stopped first.
    /// </summary>
    /// <param name="address">A machine and a port - <c>192.168.1.20:7777</c>, <c>play.example.com</c> - <see cref="DefaultPort"/> where it names none.</param>
    /// <exception cref="ArgumentException">No address.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where it names no machine.</exception>
    public void Join(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        Reset();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_join(_world.CheckedHandle, address, Protocol));
        Refresh();
    }

    /// <summary>Stops serving or playing, telling the other side; nothing where it is doing neither.</summary>
    public void Stop()
    {
        if (_mode == 0)
        {
            return;
        }

        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_stop(_world.CheckedHandle));
        Reset();
    }

    private void Start(int port, int maxPlayers, bool hosts)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPlayers, 1);
        Reset();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_serve(_world.CheckedHandle, (uint)port, (uint)maxPlayers, Protocol, hosts ? 1u : 0u));
        Refresh();
    }

    /// <summary>What it is doing, from the engine: its mode and port.</summary>
    private void Refresh()
    {
        NativeNetState state;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_state(_world.CheckedHandle, &state));
        _mode = state.Mode;
        Port = (int)state.Port;
    }

    private void Reset()
    {
        _mode = 0;
        Port = 0;
        _players.Clear();
        _joined.Clear();
        _left.Clear();
        _receivedLength = 0;
        _outgoingLength = 0;
        Client.Reset();
    }

    /// <summary>Reads what arrived since the last frame: before the game's systems, once a frame. A network that can no longer be read is stopped, and said in the log.</summary>
    internal void BeginFrame()
    {
        _joined.Clear();
        _left.Clear();
        Client.BeginFrame();
        _receivedLength = 0;
        if (_mode == 0)
        {
            return;
        }

        byte* bytes;
        uint length;
        int status = AbyssFfi.abyss_net_receive(_world.CheckedHandle, &bytes, &length);
        if (status != AbyssStatus.Ok)
        {
            Log.Write(LogSeverity.Error, "network", $"the network stopped: {AbyssFfi.LastErrorMessage()}");
            Reset();
            return;
        }

        if (_received.Length < length)
        {
            _received = new byte[Math.Max((int)length, _received.Length * 2)];
        }

        new ReadOnlySpan<byte>(bytes, (int)length).CopyTo(_received);
        _receivedLength = (int)length;
        Told();
    }

    /// <summary>Sends what the game's systems sent this frame: after them, once a frame.</summary>
    internal void EndFrame()
    {
        if (_mode == 0)
        {
            _outgoingLength = 0;
            return;
        }

        int status;
        fixed (byte* bytes = _outgoing)
        {
            status = AbyssFfi.abyss_net_send(_world.CheckedHandle, bytes, (uint)_outgoingLength);
        }

        _outgoingLength = 0;
        if (status != AbyssStatus.Ok)
        {
            Log.Write(LogSeverity.Error, "network", $"what this frame sent was not sent: {AbyssFfi.LastErrorMessage()}");
        }
    }

    /// <summary>The players who joined and left, and this player's own connection, from what arrived.</summary>
    private void Told()
    {
        ReadOnlySpan<byte> batch = Arrived;
        for (int at = 0; at < batch.Length;)
        {
            byte kind = batch[at];
            switch (kind)
            {
                case JoinedKind:
                    var joined = new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]));
                    _players.Add(joined);
                    _joined.Add(joined);
                    break;
                case LeftKind:
                    var left = new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]));
                    _players.Remove(left);
                    _left.Add(new NetLeft(left, (NetLeaveReason)batch[at + 9]));
                    break;
                case ConnectedKind:
                    Client.Connected(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..])));
                    break;
                case DisconnectedKind:
                    Client.Disconnected((NetLeaveReason)batch[at + 1]);
                    break;
                default:
                    break;
            }

            at = Next(batch, at);
        }
    }

    /// <summary>What arrived this frame, as one batch.</summary>
    internal ReadOnlySpan<byte> Arrived => _received.AsSpan(0, _receivedLength);

    internal IReadOnlyList<NetPlayer> Players => _players;

    internal ReadOnlySpan<NetPlayer> JoinedNow => CollectionsMarshal.AsSpan(_joined);

    internal ReadOnlySpan<NetLeft> LeftNow => CollectionsMarshal.AsSpan(_left);

    /// <summary>Where the entry after the one at <paramref name="at"/> begins.</summary>
    internal static int Next(ReadOnlySpan<byte> batch, int at) => batch[at] switch
    {
        ToServer => at + 13 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 9)..]),
        ToClient => at + 5 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 1)..]),
        JoinedKind or ConnectedKind => at + 9,
        LeftKind => at + 10,
        DisconnectedKind => at + 2,
        _ => batch.Length,
    };

    /// <summary>Queues <paramref name="message"/> to send at the frame's end: to the server, to one player, or to all but one.</summary>
    internal void Queue<T>(byte kind, ulong target, in T message)
        where T : unmanaged, INetMessage
    {
        int size = Unsafe.SizeOf<T>();
        int entry = 1 + (kind == ToServer ? 0 : 8) + 1 + 4 + 8 + size;
        if (_outgoing.Length - _outgoingLength < entry)
        {
            Array.Resize(ref _outgoing, Math.Max(_outgoing.Length * 2, _outgoingLength + entry));
        }

        Span<byte> into = _outgoing.AsSpan(_outgoingLength, entry);
        int at = 0;
        into[at++] = kind;
        if (kind != ToServer)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(into[at..], target);
            at += 8;
        }

        into[at++] = (byte)T.NetMessageChannel;
        BinaryPrimitives.WriteUInt32LittleEndian(into[at..], (uint)(8 + size));
        at += 4;
        BinaryPrimitives.WriteUInt64LittleEndian(into[at..], T.NetMessageId);
        at += 8;
        MemoryMarshal.Write(into[at..], in message);
        _outgoingLength += entry;
    }

    internal void ThrowIfNotServing()
    {
        if (!IsServer)
        {
            throw new InvalidOperationException("The game does not serve: start it with world.Network.Host or world.Network.Serve first.");
        }
    }

    internal void ThrowIfNotPlaying()
    {
        if (!IsClient)
        {
            throw new InvalidOperationException("The game plays on no server: start it with world.Network.Join or world.Network.Host first.");
        }
    }

    internal void Kick(NetPlayer player) => AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_kick(_world.CheckedHandle, player.Id));

    /// <summary>FNV-1a, 64 bits, of <paramref name="text"/>'s UTF-16: a number the same in every copy of the game for the same text.</summary>
    internal static ulong Fnv1a(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash = (hash ^ (byte)c) * 1099511628211UL;
            hash = (hash ^ (byte)(c >> 8)) * 1099511628211UL;
        }

        return hash;
    }
}

/// <summary>A server's side of the game's network: its players, what they sent, and what to send them. From <see cref="GameNetwork.Server"/>.</summary>
public sealed class NetServer
{
    private readonly GameNetwork _network;

    internal NetServer(GameNetwork network) => _network = network;

    /// <summary>The players on the server now, a host's own among them, in the order they joined.</summary>
    public IReadOnlyList<NetPlayer> Players => _network.Players;

    /// <summary>The players who joined this frame.</summary>
    public ReadOnlySpan<NetPlayer> Joined => _network.JoinedNow;

    /// <summary>The players who left this frame, and why.</summary>
    public ReadOnlySpan<NetLeft> Left => _network.LeftNow;

    /// <summary>Sends <paramref name="message"/> to <paramref name="player"/>, at the frame's end.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    /// <param name="player">Who.</param>
    /// <param name="message">What.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void Send<T>(NetPlayer player, in T message)
        where T : unmanaged, INetMessage
    {
        _network.ThrowIfNotServing();
        _network.Queue(GameNetwork.ToPlayer, player.Id, in message);
    }

    /// <summary>Sends <paramref name="message"/> to every player, at the frame's end.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    /// <param name="message">What.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void SendToAll<T>(in T message)
        where T : unmanaged, INetMessage => SendToAll(in message, NetPlayer.None);

    /// <summary>Sends <paramref name="message"/> to every player but <paramref name="except"/>, at the frame's end.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    /// <param name="message">What.</param>
    /// <param name="except">Who not: the player who sent what it passes on, say.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void SendToAll<T>(in T message, NetPlayer except)
        where T : unmanaged, INetMessage
    {
        _network.ThrowIfNotServing();
        _network.Queue(GameNetwork.ToAll, except.Id, in message);
    }

    /// <summary>The messages of one kind players sent that arrived this frame, each with who sent it; none where the game does not serve.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    public ServerMessages<T> Received<T>()
        where T : unmanaged, INetMessage => new(_network);

    /// <summary>Lets <paramref name="player"/> go, telling them so.</summary>
    /// <param name="player">Who.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void Kick(NetPlayer player)
    {
        _network.ThrowIfNotServing();
        _network.Kick(player);
    }
}

/// <summary>A player's side of the game's network: its connection, what the server sent, and what to send it. From <see cref="GameNetwork.Client"/>.</summary>
public sealed class NetClient
{
    private readonly GameNetwork _network;

    internal NetClient(GameNetwork network) => _network = network;

    /// <summary>Whether the server has taken this player.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>Whether it is asking a server to take it, which has not answered yet.</summary>
    public bool IsConnecting => _network.IsClient && !IsConnected && DisconnectReason == NetLeaveReason.None;

    /// <summary>The server's number for this player; none until it is taken.</summary>
    public NetPlayer Player { get; private set; }

    /// <summary>Whether the server took this player this frame.</summary>
    public bool JustConnected { get; private set; }

    /// <summary>Whether this player's connection ended this frame: refused, let go, or the server gone; <see cref="DisconnectReason"/> says why.</summary>
    public bool JustDisconnected { get; private set; }

    /// <summary>Why this player's connection ended; <see cref="NetLeaveReason.None"/> while it has not.</summary>
    public NetLeaveReason DisconnectReason { get; private set; }

    /// <summary>Sends <paramref name="message"/> to the server, at the frame's end.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    /// <param name="message">What.</param>
    /// <exception cref="InvalidOperationException">The game plays on no server.</exception>
    public void Send<T>(in T message)
        where T : unmanaged, INetMessage
    {
        _network.ThrowIfNotPlaying();
        _network.Queue(GameNetwork.ToServer, 0, in message);
    }

    /// <summary>The messages of one kind the server sent that arrived this frame; none where the game plays on no server.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    public ClientMessages<T> Received<T>()
        where T : unmanaged, INetMessage => new(_network);

    internal void BeginFrame()
    {
        JustConnected = false;
        JustDisconnected = false;
    }

    internal void Connected(NetPlayer player)
    {
        Player = player;
        IsConnected = true;
        JustConnected = true;
    }

    internal void Disconnected(NetLeaveReason reason)
    {
        IsConnected = false;
        JustDisconnected = true;
        DisconnectReason = reason;
    }

    internal void Reset()
    {
        IsConnected = false;
        Player = NetPlayer.None;
        JustConnected = false;
        JustDisconnected = false;
        DisconnectReason = NetLeaveReason.None;
    }
}

/// <summary>The messages of one kind a server received this frame, each with its sender: what <c>foreach</c> walks, allocating nothing.</summary>
/// <typeparam name="T">The message.</typeparam>
public readonly struct ServerMessages<T>
    where T : unmanaged, INetMessage
{
    private readonly GameNetwork _network;

    internal ServerMessages(GameNetwork network) => _network = network;

    /// <summary>Walks them, in the order they arrived.</summary>
    public Enumerator GetEnumerator() => new(_network);

    /// <summary>Walks the messages.</summary>
    public ref struct Enumerator
    {
        private readonly ReadOnlySpan<byte> _batch;
        private int _at;

        internal Enumerator(GameNetwork network)
        {
            _batch = network.Arrived;
            _at = 0;
            Current = default;
        }

        /// <summary>The message it is at.</summary>
        public Received<T> Current { get; private set; }

        /// <summary>Moves to the next message of this kind; false past the last.</summary>
        public bool MoveNext()
        {
            while (_at < _batch.Length)
            {
                int at = _at;
                _at = GameNetwork.Next(_batch, at);
                if (_batch[at] != GameNetwork.ToServer)
                {
                    continue;
                }

                ReadOnlySpan<byte> message = _batch[(at + 13).._at];
                if (Message.Read(message, out T read))
                {
                    Current = new Received<T>(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(_batch[(at + 1)..])), read);
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>The messages of one kind a player received this frame: what <c>foreach</c> walks, allocating nothing.</summary>
/// <typeparam name="T">The message.</typeparam>
public readonly struct ClientMessages<T>
    where T : unmanaged, INetMessage
{
    private readonly GameNetwork _network;

    internal ClientMessages(GameNetwork network) => _network = network;

    /// <summary>Walks them, in the order they arrived.</summary>
    public Enumerator GetEnumerator() => new(_network);

    /// <summary>Walks the messages.</summary>
    public ref struct Enumerator
    {
        private readonly ReadOnlySpan<byte> _batch;
        private int _at;

        internal Enumerator(GameNetwork network)
        {
            _batch = network.Arrived;
            _at = 0;
            Current = default;
        }

        /// <summary>The message it is at.</summary>
        public T Current { get; private set; }

        /// <summary>Moves to the next message of this kind; false past the last.</summary>
        public bool MoveNext()
        {
            while (_at < _batch.Length)
            {
                int at = _at;
                _at = GameNetwork.Next(_batch, at);
                if (_batch[at] != GameNetwork.ToClient)
                {
                    continue;
                }

                if (Message.Read(_batch[(at + 5).._at], out T read))
                {
                    Current = read;
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>A message as it crosses: its kind's number, then its bytes.</summary>
file static class Message
{
    /// <summary>Reads a <typeparamref name="T"/> from <paramref name="message"/> where that is what it is, of the size it is.</summary>
    internal static bool Read<T>(ReadOnlySpan<byte> message, out T read)
        where T : unmanaged, INetMessage
    {
        if (message.Length == 8 + Unsafe.SizeOf<T>() && BinaryPrimitives.ReadUInt64LittleEndian(message) == T.NetMessageId)
        {
            read = MemoryMarshal.Read<T>(message[8..]);
            return true;
        }

        read = default;
        return false;
    }
}

public sealed partial class World
{
    private GameNetwork? _network;

    /// <summary>The game's network: hosting, serving, joining, and the messages between a server and its players; see <see cref="GameNetwork"/>.</summary>
    public GameNetwork Network => _network ??= new GameNetwork(this);
}
