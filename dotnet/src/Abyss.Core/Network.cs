using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a message is delivered.</summary>
public enum NetChannel : byte
{
    /// <summary>Maybe, and in any order: what matters little if lost and is soon stale, such as a spark or a sound.</summary>
    Unreliable = 0,

    /// <summary>Surely, in any order: what must arrive, alone, such as a pickup taken.</summary>
    Reliable = 1,

    /// <summary>Surely, and in the order sent: what must arrive and builds on what came before, such as a chat line.</summary>
    ReliableOrdered = 2,

    /// <summary>
    /// Maybe, and never older than a message of this channel already read, which drops one that arrives after a message
    /// sent later: what is sent again and again, where only the newest matters, such as where something is.
    /// </summary>
    UnreliableSequenced = 3,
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

    /// <summary>
    /// The server takes only players with a connect token, and this one had none, or one that expired, was spent or was
    /// made with another key; or the server takes anyone, and this player gave a token. See <see cref="NetToken"/>.
    /// </summary>
    TokenRefused = 7,

    /// <summary>
    /// The system would not send to the server: no way to it, or on iOS, the player has not let the game reach the local
    /// network (Settings &gt; Privacy &amp; Security &gt; Local Network). A player still joining tries for 30 seconds of play
    /// first, not counting the time iOS stops the game to ask the player.
    /// </summary>
    Unreachable = 8,

    /// <summary>The relay has no game of the code joined by (<see cref="GameNetwork.JoinByCode"/>): there never was one, or it ended.</summary>
    NoSuchGame = 9,

    /// <summary>The relay takes no more for now: too many games, or too many codes tried from this player's network.</summary>
    RelayBusy = 10,
}

/// <summary>What the relay a server hosts through is doing for it (<see cref="NetServer.RelayStatus"/>).</summary>
public enum NetRelayStatus : byte
{
    /// <summary>It hosts through no relay.</summary>
    None = 0,

    /// <summary>Asking the relay for a game, for a few moments.</summary>
    Opening = 1,

    /// <summary>The relay carries the game: players join it by its <see cref="NetServer.JoinCode"/>.</summary>
    Open = 2,

    /// <summary>The relay takes no more games for now.</summary>
    Busy = 3,

    /// <summary>The relay did not answer for ten seconds: no way to it, or it is down.</summary>
    Unreachable = 4,

    /// <summary>The relay no longer has the game, and its players there were let go: it started again, or nothing came from this server for ten seconds.</summary>
    Lost = 5,

    /// <summary>The relay speaks another version: the engine is too old for it.</summary>
    OtherVersion = 6,

    /// <summary>
    /// The relay carries no game of this game's online project: the game is linked to none (Project Settings &gt; Services),
    /// or to one the relay does not know.
    /// </summary>
    UnknownProject = 7,

    /// <summary>The game's online project used what it may of the relay for now.</summary>
    OverAllowance = 8,
}

/// <summary>A player who left a server this frame, and why.</summary>
/// <param name="Player">Who.</param>
/// <param name="Reason">Why.</param>
public readonly record struct NetLeft(NetPlayer Player, NetLeaveReason Reason);

/// <summary>How a connection is doing, as it measures itself; all zero where there is no connection, as for a host's own player.</summary>
/// <param name="RoundTripTime">Seconds from a packet sent to its being answered, smoothed: what a game shows as its ping, in milliseconds, times 1000.</param>
/// <param name="PacketLoss">The share of packets lost lately, 0 to 1.</param>
/// <param name="BytesSentPerSecond">Bytes sent a second, lately.</param>
/// <param name="BytesReceivedPerSecond">Bytes received a second, lately.</param>
/// <param name="CorrectionsPerSecond">
/// How many times, over the last second, a player put the copies it predicts where the server has them
/// (<see cref="NetMovement.Predicted"/>): none while its prediction agrees with the server; on a server, none.
/// </param>
public readonly record struct NetStats(float RoundTripTime, float PacketLoss, float BytesSentPerSecond, float BytesReceivedPerSecond, int CorrectionsPerSecond);

/// <summary>A message a server received, and the player who sent it.</summary>
/// <typeparam name="T">The message.</typeparam>
/// <param name="From">The player who sent it.</param>
/// <param name="Message">What they sent.</param>
public readonly record struct NetReceived<T>(NetPlayer From, T Message)
    where T : unmanaged, INetMessage;

/// <summary>
/// The game's network: a server, a player of one, or both at once (a host, who plays on its own server); from
/// <see cref="World.Network"/>.
/// </summary>
/// <remarks>
/// <para>
/// Start it with <see cref="Host"/>, <see cref="Serve"/> or <see cref="Join"/>, from a menu's button or a plugin; it
/// stops with <see cref="Stop"/>, and as the game ends. Then each frame, before the game's systems and its fixed
/// steps, it reads what arrived, and after them it sends what they sent: <see cref="Server"/> is the server's side, and
/// <see cref="Client"/> a player's. A host has both, and what its own player and its server send each other never
/// crosses the network.
/// </para>
/// <para>
/// The frame's systems and the fixed systems (<see cref="Schedule.Fixed"/>) each read what arrived once: a frame's
/// systems in the frame it arrived, as it is gone the frame after, and the fixed systems in the first step after it
/// arrived, though a frame may take no step or several. Who joined and left, and whether this player just connected,
/// are read the same way. A player of another version of the game - another Product, Version or engine - is refused.
/// </para>
/// <para>
/// A server takes players over UDP, and over WebSockets on the TCP port of the same number, as a game in a browser has
/// no UDP: desktop, mobile and browser players play together. A game in a browser, which cannot listen, always hosts
/// and serves through the relay alone.
/// </para>
/// <para>
/// A host on a network at home is reached only by players on the same network, or after its router forwards the port.
/// Hosted with <c>relay: true</c>, it is reached from anywhere through the engine's relay too, which gives it a code
/// (<see cref="NetServer.JoinCode"/>) its players join by with <see cref="JoinByCode"/>.
/// </para>
/// <para>
/// Everything that crosses is encrypted, and a packet changed on the way or sent again by someone else is dropped. A
/// server started with no key takes anyone who plays the same version: a game on a network at home, or among friends.
/// One given a <see cref="NetKey"/> takes only players with a <see cref="NetToken"/> made with it, which the game's
/// backend makes for each player it lets in.
/// </para>
/// </remarks>
public sealed unsafe partial class GameNetwork
{
    /// <summary>The port a game serves on, and joins at, where it says none.</summary>
    public const int DefaultPort = 7777;

    /// <summary>
    /// Whether every world of this process serves on this computer's own address alone, so only players on this computer
    /// join: what the engine's own tests serve on, as a firewall asks nothing of a server no other computer reaches.
    /// </summary>
    internal static bool ServesHereOnly { get; set; }

    // A batch's kinds, as abyss_core::net numbers them.
    internal const byte ToServer = 1;
    internal const byte ToClient = 2;
    private const byte JoinedKind = 3;
    private const byte LeftKind = 4;
    private const byte ConnectedKind = 5;
    private const byte DisconnectedKind = 6;
    internal const byte ToPlayer = 7;
    internal const byte ToAll = 8;
    private const byte SpawnKind = 9;
    private const byte DespawnKind = 10;
    private const byte ScenesToldKind = 11;
    private const byte RelayKind = 12;

    /// <summary>How many symbols a relay's code has: <c>abyss_net::relay::CODE_LENGTH</c>.</summary>
    private const int CodeLength = 6;

    private readonly World _world;
    private readonly List<NetPlayer> _players = [];

    /// <summary>The account and data of the connect token each player joined with, where it named or carried any.</summary>
    private readonly Dictionary<ulong, (ulong Account, byte[] Data)> _tokens = [];

    /// <summary>What arrived this frame, for the frame's systems.</summary>
    private readonly Arrivals _forFrame = new();

    /// <summary>What arrived since the last fixed step, for the next one's systems.</summary>
    private readonly Arrivals _forSteps = new();

    private byte[] _outgoing = new byte[4096];
    private int _outgoingLength;
    private uint _mode;

    /// <summary>Whether this frame's arrivals are read: by its first fixed step, or by the frame where it takes none.</summary>
    private bool _read;

    /// <summary>The prefabs a server's entities are copied from, loaded once each while the game plays on it.</summary>
    private readonly Dictionary<AssetGuid, PrefabId> _prefabs = [];

    /// <summary>The entities this player made of its server's, despawned as the connection ends.</summary>
    private readonly HashSet<ulong> _copies = [];

    /// <summary>Owners a server gave its entities this frame, told the engine as it sends.</summary>
    private readonly List<(ulong Entity, NetPlayer Owner)> _owners = [];

    /// <summary>The scenes this player loaded as its server has them, by their paths inside the assets.</summary>
    private readonly Dictionary<string, SceneId> _followed = new(StringComparer.Ordinal);

    /// <summary>The scenes the server last said it has, by their paths inside the assets.</summary>
    private List<string> _serverScenes = [];

    internal GameNetwork(World world)
    {
        _world = world;
        Server = new NetServer(this);
        Client = new NetClient(this);
        Lobbies = new NetLobbies(world, this);
        HostedLobby = new NetHostedLobby(world, this);
    }

    /// <summary>The server's side: its players, and what they sent. Only while it serves (<see cref="IsServer"/>).</summary>
    public NetServer Server { get; }

    /// <summary>A player's side: its connection, and what the server sent. Only while it plays (<see cref="IsClient"/>).</summary>
    public NetClient Client { get; }

    /// <summary>The engine's lobbies, which players find a game to join in; a host lists its game as <see cref="NetServer.Lobby"/>.</summary>
    public NetLobbies Lobbies { get; }

    /// <summary>The lobby a host lists its game as, kept while it hosts again.</summary>
    internal NetHostedLobby HostedLobby { get; }

    /// <summary>How many players it serves at most, its own among them; 0 while it serves none.</summary>
    internal int MaxPlayers { get; private set; }

    /// <summary>Whether it serves: with <see cref="Serve"/>, or as a host.</summary>
    public bool IsServer => _mode is 1 or 3;

    /// <summary>Whether it plays: on a server elsewhere with <see cref="Join"/>, or as a host.</summary>
    public bool IsClient => _mode is 2 or 3;

    /// <summary>Whether it serves and plays at once: started with <see cref="Host"/>.</summary>
    public bool IsHost => _mode == 3;

    /// <summary>Whether it is doing anything.</summary>
    public bool IsActive => _mode != 0;

    /// <summary>The port it serves on: the one the system picked where it was asked for port 0; 0 when it does not serve, or serves through a relay alone.</summary>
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
    /// <param name="key">Where it names one, only players with a <see cref="NetToken"/> made with it join; with none, anyone who plays the same version does.</param>
    /// <param name="relay">
    /// Whether it hosts through the engine's relay too, for players who cannot reach this machine: a moment later the relay
    /// gives it a <see cref="NetServer.JoinCode"/>, which they join by with <see cref="JoinByCode"/> from anywhere. Players
    /// on its own network still join at its address. The relay takes 16 players a game at most, its host not counted. A
    /// game in a browser, which cannot listen, always hosts through the relay alone, on no port.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A port outside 0 to 65535, or no room for a player.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where the port is another program's, or the relay's address names no machine.</exception>
    public void Host(int port = DefaultPort, int maxPlayers = 8, NetKey? key = null, bool relay = false) => Start(port, maxPlayers, hosts: true, key, relay);

    /// <summary>
    /// Serves on <paramref name="port"/> for <paramref name="maxPlayers"/>, playing none of its own: a dedicated server.
    /// What it did before is stopped first.
    /// </summary>
    /// <param name="port">The port, on every network of this machine: <see cref="DefaultPort"/> unless it says; 0 for one the system picks.</param>
    /// <param name="maxPlayers">How many players at most.</param>
    /// <param name="key">Where it names one, only players with a <see cref="NetToken"/> made with it join; with none, anyone who plays the same version does.</param>
    /// <param name="relay">Whether it serves through the engine's relay too, as <see cref="Host"/> does; in a browser, always.</param>
    /// <exception cref="ArgumentOutOfRangeException">A port outside 0 to 65535, or no room for a player.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where the port is another program's, or the relay's address names no machine.</exception>
    public void Serve(int port = DefaultPort, int maxPlayers = 8, NetKey? key = null, bool relay = false) => Start(port, maxPlayers, hosts: false, key, relay);

    /// <summary>
    /// Joins the server at <paramref name="address"/> as a player: <see cref="NetClient.IsConnected"/> once it takes the
    /// player, <see cref="NetClient.JustDisconnected"/> where it refuses. What it did before is stopped first.
    /// </summary>
    /// <param name="address">
    /// A machine and a port - <c>192.168.1.20:7777</c>, <c>play.example.com</c> - <see cref="DefaultPort"/> where it names
    /// none, joined over UDP; or a WebSocket's, <c>ws://play.example.com:7777</c>. A game in a browser, which has no UDP,
    /// joins every address over a WebSocket: <c>wss://</c> on a page served over https, which may open no other.
    /// </param>
    /// <param name="token">The token the game's backend made for this player, for a server that takes only players with one; none for a server that takes anyone.</param>
    /// <exception cref="ArgumentException">No address.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where it names no machine.</exception>
    public void Join(string address, NetToken? token = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        Reset();
        ReadOnlySpan<byte> bytes = token is null ? default : token.Bytes;
        fixed (byte* pointer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_join(_world.CheckedHandle, address, Protocol, pointer, (uint)bytes.Length));
        }

        Refresh();
    }

    /// <summary>
    /// Joins the game of <paramref name="code"/> through the relay its host hosts through (<see cref="Host"/> with
    /// <c>relay: true</c>), from anywhere: <see cref="NetClient.IsConnected"/> once its server takes the player,
    /// <see cref="NetClient.JustDisconnected"/> where it refuses, or the relay has no game of the code
    /// (<see cref="NetLeaveReason.NoSuchGame"/>). What it did before is stopped first.
    /// </summary>
    /// <param name="code">The host's <see cref="NetServer.JoinCode"/>: six letters and digits, in any case, spaces and dashes skipped.</param>
    /// <param name="token">The token the game's backend made for this player, for a host that takes only players with one; none for one that takes anyone.</param>
    /// <exception cref="ArgumentException">No code, or what is no code.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.Network"/> where the relay's address names no machine.</exception>
    public void JoinByCode(string code, NetToken? token = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Reset();
        ReadOnlySpan<byte> bytes = token is null ? default : token.Bytes;
        int status;
        fixed (byte* pointer = bytes)
        {
            status = AbyssFfi.abyss_net_join_code(_world.CheckedHandle, code, RelayAddress, Protocol, pointer, (uint)bytes.Length);
        }

        if (status == AbyssStatus.InvalidChoice)
        {
            throw new ArgumentException(AbyssFfi.LastErrorMessage());
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_net_join_code));
        Refresh();
    }

    /// <summary>
    /// The relay hosting and joining by code go through: a machine and a port, or a WebSocket's address; null for the
    /// engine's own. What the engine's tests, and a game's <c>--relay</c>, name a relay on this computer with.
    /// </summary>
    internal string? RelayAddress { get; set; }

    /// <summary>What the relay this server hosts through is doing for it; see <see cref="NetServer.RelayStatus"/>.</summary>
    internal NetRelayStatus Relay { get; private set; }

    /// <summary>The code this server's players join by through its relay; see <see cref="NetServer.JoinCode"/>.</summary>
    internal string? JoinCode { get; private set; }

    /// <summary>The key the relay gave this server with its code, 32 hexadecimal digits: what proves to the engine's lobbies that the game is this host's.</summary>
    internal string? HostKey { get; private set; }

    /// <summary>The time a worse network made on purpose adds to a round trip, in seconds; 0 for the network as it is. See <see cref="Simulate"/>.</summary>
    public float SimulatedPing { get; private set; }

    /// <summary>The share of what this copy sends that a worse network made on purpose loses, 0 to 1. See <see cref="Simulate"/>.</summary>
    public float SimulatedLoss { get; private set; }

    /// <summary>
    /// Makes the network worse than it is, on purpose, to try the game on one machine as players far away would play it: what
    /// this copy sends held for half of <paramref name="ping"/> - so a round trip between two copies that both make it is
    /// that much longer - and a <paramref name="loss"/> share of it lost. Kept across hosting, serving and joining; 0 and 0
    /// for the network as it is.
    /// </summary>
    /// <remarks>The editor's Play makes it as Project Settings' Multiplayer says, and a built game as <c>--ping</c> and <c>--loss</c> on its command line do.</remarks>
    /// <param name="ping">Seconds more to a round trip, 0 to 20.</param>
    /// <param name="loss">The share of what is sent lost, 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">A ping outside 0 to 20 seconds, or a loss outside 0 to 1.</exception>
    public void Simulate(float ping, float loss)
    {
        if (!(ping >= 0f && ping <= 20f))
        {
            throw new ArgumentOutOfRangeException(nameof(ping), ping, "A simulated ping is 0 to 20 seconds.");
        }

        if (!(loss >= 0f && loss <= 1f))
        {
            throw new ArgumentOutOfRangeException(nameof(loss), loss, "A simulated loss is 0 to 1.");
        }

        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_simulate(_world.CheckedHandle, ping / 2f, loss));
        SimulatedPing = ping;
        SimulatedLoss = loss;
    }

    /// <summary>Stops serving or playing, telling the other side; nothing where it is doing neither.</summary>
    public void Stop()
    {
        if (_mode == 0)
        {
            return;
        }

        // A loop that ended took the world, and the engine's network stopped with it as it went, telling the other
        // side (abyss_core::net, Network's Drop): nothing is left to stop, as a game stopped by its renderer finds.
        if (!_world.LoopEnded)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_stop(_world.CheckedHandle));
        }

        Reset();
    }

    private void Start(int port, int maxPlayers, bool hosts, NetKey? key, bool relay)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPlayers, 1);
        Reset();
        ReadOnlySpan<byte> bytes = key is null ? default : key.Bytes;
        // The online project the engine's relay knows the game by, its UUID's bytes in the order it is written.
        Span<byte> project = stackalloc byte[16];
        bool named = _world.Application.OnlineProject is { } online && online.TryWriteBytes(project, bigEndian: true, out _);
        fixed (byte* pointer = bytes)
        fixed (byte* projectPointer = project)
        {
            uint how = (hosts ? AbyssFfi.NetHosts : 0u) | (ServesHereOnly ? AbyssFfi.NetHereOnly : 0u) | (relay ? AbyssFfi.NetRelays : 0u);
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_serve(_world.CheckedHandle, (uint)port, (uint)maxPlayers, Protocol, how, pointer, (uint)bytes.Length, RelayAddress, named ? projectPointer : null));
        }

        MaxPlayers = maxPlayers;

        Refresh();
    }

    /// <summary>
    /// What it is doing, from the engine: its mode, its port, and what its relay is doing for it, asking from the moment
    /// it serves through one, before any frame told it.
    /// </summary>
    private void Refresh()
    {
        NativeNetState state;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_state(_world.CheckedHandle, &state));
        _mode = state.Mode;
        Port = (int)state.Port;
        Relay = (NetRelayStatus)state.Relay;
    }

    private void Reset()
    {
        _mode = 0;
        Port = 0;
        MaxPlayers = 0;
        HostedLobby.Forget();
        Relay = NetRelayStatus.None;
        JoinCode = null;
        HostKey = null;
        _players.Clear();
        _tokens.Clear();
        _forFrame.Clear();
        _forSteps.Clear();
        _outgoingLength = 0;
        _owners.Clear();
        _followed.Clear();
        _serverScenes = [];
        ForgetSeen();
        Client.Reset();
        // The copies and their prefabs went with a world whose loop ended.
        if (_world.LoopEnded)
        {
            _copies.Clear();
        }
        else
        {
            DespawnCopies();
            foreach (PrefabId prefab in _prefabs.Values)
            {
                _world.Release(prefab);
            }
        }

        _prefabs.Clear();
    }

    /// <summary>Before the frame's systems: what arrived, read where no fixed step of this frame read it.</summary>
    internal void BeginFrame() => Read();

    /// <summary>Before a fixed step's systems: what arrived, read where no step of this frame read it before.</summary>
    internal void BeginStep() => Read();

    /// <summary>After a fixed step's systems: what they read is theirs no longer.</summary>
    internal void EndStep() => _forSteps.Clear();

    /// <summary>
    /// Reads what arrived since the last frame, once a frame, before whichever runs first, its first fixed step or its
    /// systems: the frame's, and the fixed steps' along with what no step read yet where the game takes steps. A network
    /// that can no longer be read is stopped, and said in the log.
    /// </summary>
    private void Read()
    {
        if (_read)
        {
            return;
        }

        _read = true;
        _forFrame.Clear();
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

        var batch = new ReadOnlySpan<byte>(bytes, (int)length);
        Told(batch);
        Copied(batch);
        Followed(batch);
        _forFrame.Add(batch);

        // Kept only where steps are taken to read it: a game of no fixed clock would keep it all.
        if (_world.TakesFixedSteps)
        {
            _forSteps.Add(batch);
        }
    }

    /// <summary>Sends what the game's systems sent this frame: after them, once a frame.</summary>
    internal void EndFrame()
    {
        _read = false;
        HostedLobby.Update();
        if (_mode == 0)
        {
            _outgoingLength = 0;
            _owners.Clear();
            return;
        }

        foreach ((ulong entity, NetPlayer owner) in _owners)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_own(_world.CheckedHandle, entity, owner.Id));
        }

        _owners.Clear();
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

    /// <summary>The players on the server, and this player's own connection, as what arrived says.</summary>
    private void Told(ReadOnlySpan<byte> batch)
    {
        for (int at = 0; at < batch.Length; at = Next(batch, at))
        {
            switch (batch[at])
            {
                case JoinedKind:
                    ulong joined = BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]);
                    ulong account = BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 9)..]);
                    int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 17)..]);
                    _players.Add(new NetPlayer(joined));
                    if (account != 0 || length > 0)
                    {
                        _tokens[joined] = (account, batch.Slice(at + 21, length).ToArray());
                    }

                    break;
                case LeftKind:
                    ulong left = BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]);
                    _players.Remove(new NetPlayer(left));
                    _tokens.Remove(left);
                    break;
                case ConnectedKind:
                    Client.Connected(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..])));
                    break;
                case DisconnectedKind:
                    Client.Disconnected((NetLeaveReason)batch[at + 1]);
                    DespawnCopies();
                    break;
                case RelayKind:
                    Relay = (NetRelayStatus)batch[at + 1];
                    int givenLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 2)..]);
                    ReadOnlySpan<byte> given = batch.Slice(at + 6, givenLength);
                    JoinCode = given.Length >= CodeLength ? System.Text.Encoding.ASCII.GetString(given[..CodeLength]) : null;
                    HostKey = given.Length > CodeLength ? Convert.ToHexStringLower(given[CodeLength..]) : null;
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// The entities a server copies to this player built, each an instance of its prefab where the server has it, and those
    /// the server despawned despawned, as what arrived says.
    /// </summary>
    private void Copied(ReadOnlySpan<byte> batch)
    {
        CommandBuffer? despawned = null;
        for (int at = 0; at < batch.Length; at = Next(batch, at))
        {
            if (batch[at] == SpawnKind)
            {
                ulong id = BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]);
                var prefab = AssetGuid.FromHalves(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 9)..]), BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 17)..]));
                ReadOnlySpan<float> place = MemoryMarshal.Cast<byte, float>(batch.Slice(at + 25, 28));
                if (!_prefabs.TryGetValue(prefab, out PrefabId loaded))
                {
                    loaded = _world.LoadPrefab(prefab);
                    _prefabs[prefab] = loaded;
                }

                ulong copy = _world.Instantiate(loaded, new Vector3(place[0], place[1], place[2]), new Quaternion(place[3], place[4], place[5], place[6]));
                _copies.Add(copy);
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_bind(_world.CheckedHandle, id, copy));
            }
            else if (batch[at] == DespawnKind)
            {
                ulong copy = BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..]);
                _copies.Remove(copy);
                (despawned ??= _world.CreateCommandBuffer()).Despawn(copy);
            }
        }

        if (despawned is not null)
        {
            _world.Apply(despawned);
        }
    }

    /// <summary>
    /// The scenes the server has loaded, which this player is to have too, as what arrived says: each it lacks loaded beside
    /// its own, and each the server no longer has unloaded. A scene of the player's own the server never had is left alone.
    /// </summary>
    private void Followed(ReadOnlySpan<byte> batch)
    {
        for (int at = 0; at < batch.Length; at = Next(batch, at))
        {
            if (batch[at] != ScenesToldKind)
            {
                continue;
            }

            ReadOnlySpan<byte> told = batch.Slice(at + 5, (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 1)..]));
            int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(told);
            var scenes = new List<string>(count);
            for (int read = 4, scene = 0; scene < count; scene++)
            {
                int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(told[read..]);
                scenes.Add(System.Text.Encoding.UTF8.GetString(told.Slice(read + 4, length)));
                read += 4 + length;
            }

            Follow(scenes);
        }
    }

    /// <summary>Loads the scenes in <paramref name="scenes"/> this player lacks, and unloads those the server had and no longer has.</summary>
    private void Follow(List<string> scenes)
    {
        var mine = new Dictionary<string, SceneId>(StringComparer.Ordinal);
        foreach (SceneId scene in _world.Scenes())
        {
            string path = _world.ScenePath(scene);
            if (path.EndsWith(".scene", StringComparison.OrdinalIgnoreCase))
            {
                mine.TryAdd(AssetPath(path), scene);
            }
        }

        foreach (string path in scenes)
        {
            if (!mine.ContainsKey(path) && !_followed.ContainsKey(path))
            {
                _followed[path] = _world.SceneLoader.Load(path, SceneMode.Additive);
            }
        }

        foreach (string path in _serverScenes)
        {
            if (scenes.Contains(path))
            {
                continue;
            }

            if (mine.TryGetValue(path, out SceneId had))
            {
                _world.SceneLoader.Unload(had);
            }
            else if (_followed.TryGetValue(path, out SceneId asked))
            {
                _world.SceneLoader.Unload(asked);
            }

            _followed.Remove(path);
        }

        _serverScenes = scenes;
    }

    /// <summary>
    /// A scene's path as every copy of the game names it: inside the project's <c>assets</c> folder, with forward slashes,
    /// as <c>abyss_core::net::replication</c> names it; an editor may name a scene by the whole path to its file.
    /// </summary>
    internal static string AssetPath(string path)
    {
        string forward = path.Replace('\\', '/');
        int at = forward.LastIndexOf("/assets/", StringComparison.Ordinal);
        return at < 0 ? forward : forward[(at + "/assets/".Length)..];
    }

    /// <summary>Despawns every entity this player made of its server's: the connection is over.</summary>
    private void DespawnCopies()
    {
        if (_copies.Count == 0)
        {
            return;
        }

        CommandBuffer commands = _world.CreateCommandBuffer();
        foreach (ulong copy in _copies)
        {
            commands.Despawn(copy);
        }

        _copies.Clear();
        _world.Apply(commands);
    }

    /// <summary>Gives <paramref name="entity"/> to <paramref name="owner"/> as the frame ends.</summary>
    internal void Own(ulong entity, NetPlayer owner) => _owners.Add((entity, owner));

    /// <summary>What the systems running now read: a fixed step's inside one, the frame's otherwise.</summary>
    private Arrivals Current => _world.Time.InFixedStep ? _forSteps : _forFrame;

    /// <summary>What arrived for the systems running now, as one batch.</summary>
    internal ReadOnlySpan<byte> Arrived => Current.Batch;

    internal IReadOnlyList<NetPlayer> Players => _players;

    /// <summary>The account and data of the connect token <paramref name="player"/> joined with; none and nothing where there was none.</summary>
    internal (ulong Account, byte[] Data) TokenOf(NetPlayer player) => _tokens.GetValueOrDefault(player.Id, (0UL, []));

    internal ReadOnlySpan<NetPlayer> JoinedNow => CollectionsMarshal.AsSpan(Current.Joined);

    internal ReadOnlySpan<NetLeft> LeftNow => CollectionsMarshal.AsSpan(Current.Left);

    internal bool JustConnected => Current.Connected;

    internal bool JustDisconnected => Current.Disconnected;

    /// <summary>How the connection to <paramref name="player"/> is doing, or this player's to its server for 0; all zero for none.</summary>
    internal NetStats StatsOf(ulong player)
    {
        NativeNetStats stats;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_stats(_world.CheckedHandle, player, &stats));
        return new NetStats(stats.RoundTrip, stats.PacketLoss, stats.SentPerSecond, stats.ReceivedPerSecond, (int)stats.Corrections);
    }

    /// <summary>Where the entry after the one at <paramref name="at"/> begins.</summary>
    internal static int Next(ReadOnlySpan<byte> batch, int at) => batch[at] switch
    {
        ToServer => at + 13 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 9)..]),
        ToClient => at + 5 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 1)..]),
        JoinedKind => at + 21 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 17)..]),
        ConnectedKind => at + 9,
        LeftKind => at + 10,
        DisconnectedKind => at + 2,
        SpawnKind => at + 53,
        DespawnKind => at + 9,
        ScenesToldKind => at + 5 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 1)..]),
        RelayKind => at + 6 + (int)BinaryPrimitives.ReadUInt32LittleEndian(batch[(at + 2)..]),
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

    /// <summary>What arrived for one kind of system to read, the frame's or the fixed steps': its batches one after another, and who joined and left in them.</summary>
    private sealed class Arrivals
    {
        private byte[] _bytes = new byte[4096];
        private int _length;

        public List<NetPlayer> Joined { get; } = [];

        public List<NetLeft> Left { get; } = [];

        /// <summary>Whether this player's server took it.</summary>
        public bool Connected { get; private set; }

        /// <summary>Whether this player's connection ended.</summary>
        public bool Disconnected { get; private set; }

        public ReadOnlySpan<byte> Batch => _bytes.AsSpan(0, _length);

        public void Clear()
        {
            _length = 0;
            Joined.Clear();
            Left.Clear();
            Connected = false;
            Disconnected = false;
        }

        /// <summary>Keeps <paramref name="batch"/> after what it has, and who joined and left in it.</summary>
        public void Add(ReadOnlySpan<byte> batch)
        {
            if (_bytes.Length - _length < batch.Length)
            {
                Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, _length + batch.Length));
            }

            batch.CopyTo(_bytes.AsSpan(_length));
            _length += batch.Length;
            for (int at = 0; at < batch.Length; at = Next(batch, at))
            {
                switch (batch[at])
                {
                    case JoinedKind:
                        Joined.Add(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..])));
                        break;
                    case LeftKind:
                        Left.Add(new NetLeft(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(batch[(at + 1)..])), (NetLeaveReason)batch[at + 9]));
                        break;
                    case ConnectedKind:
                        Connected = true;
                        break;
                    case DisconnectedKind:
                        Disconnected = true;
                        break;
                    default:
                        break;
                }
            }
        }
    }
}

/// <summary>A server's side of the game's network: its players, what they sent, and what to send them. From <see cref="GameNetwork.Server"/>.</summary>
public sealed class NetServer
{
    private readonly GameNetwork _network;

    internal NetServer(GameNetwork network) => _network = network;

    /// <summary>The players on the server now, a host's own among them, in the order they joined.</summary>
    public IReadOnlyList<NetPlayer> Players => _network.Players;

    /// <summary>
    /// The code players join this server's game by through its relay (<see cref="GameNetwork.JoinByCode"/>): six letters
    /// and digits, such as <c>K7Q2MX</c>, for the game to show. Null until the relay gives one, a moment after
    /// <see cref="GameNetwork.Host"/> with <c>relay: true</c>, for a server that hosts through no relay, and once the relay
    /// no longer has the game (<see cref="RelayStatus"/>).
    /// </summary>
    public string? JoinCode => _network.JoinCode;

    /// <summary>What the relay this server hosts through is doing for it: whether its players can join by <see cref="JoinCode"/> yet, and if not, why.</summary>
    public NetRelayStatus RelayStatus => _network.Relay;

    /// <summary>
    /// The lobby this server lists its game as, once it hosts through the engine's relay: it has one while it has a
    /// <see cref="NetHostedLobby.Name"/>, set before hosting or after.
    /// </summary>
    public NetHostedLobby Lobby => _network.HostedLobby;

    /// <summary>The players who joined this frame; in a fixed step, since the step before.</summary>
    public ReadOnlySpan<NetPlayer> Joined => _network.JoinedNow;

    /// <summary>The players who left this frame, and why; in a fixed step, since the step before.</summary>
    public ReadOnlySpan<NetLeft> Left => _network.LeftNow;

    /// <summary>
    /// The account the <see cref="NetToken"/> <paramref name="player"/> joined with names: the game's backend's number for
    /// them. 0 for a player of a server that takes anyone, a host's own, or one the server does not have.
    /// </summary>
    /// <param name="player">Who.</param>
    public ulong AccountOf(NetPlayer player) => _network.TokenOf(player).Account;

    /// <summary>
    /// What the game's backend put in the <see cref="NetToken"/> <paramref name="player"/> joined with - a team, a match, a
    /// name - for the server to know. Empty for a player of a server that takes anyone, a host's own, or one the server
    /// does not have.
    /// </summary>
    /// <param name="player">Who.</param>
    public ReadOnlySpan<byte> TokenDataOf(NetPlayer player) => _network.TokenOf(player).Data;

    /// <summary>
    /// Where <paramref name="player"/>'s screen showed the server's entities as they set their inputs for the step being
    /// taken: each networked entity they did not move themselves that was elsewhere then than now, and each entity under
    /// it with it, where it was in the world. What a shot is checked against, so it hits what was under the shooter's
    /// crosshair on their screen: a physics package's <c>AsSeenBy</c> asks it. Empty for a player who saw everything where
    /// it is, such as a host's own, and where the game does not serve.
    /// </summary>
    /// <remarks>
    /// A player's screen shows every copy a tenth of a second behind the server, and the server's word took a while to reach
    /// it; their inputs for a step reach the server in time for that step. So each step's inputs say which moment of the
    /// server the player's screen showed, and the server keeps where its entities were after each of its steps, no longer
    /// than <see cref="GameNetwork.LongestRewind"/>. A player's controls cross as a component marked
    /// <see cref="NetInputAttribute"/>: a game with none has no moment to answer by.
    /// </remarks>
    /// <param name="player">Who.</param>
    /// <exception cref="InvalidOperationException">Asked first in a step inside <see cref="SystemContext.ForEachChunkParallel"/>, which may not reach the world.</exception>
    public ReadOnlySpan<NetSeen> SeenBy(NetPlayer player) => _network.SeenBy(player);

    /// <summary>How the connection to <paramref name="player"/> is doing; all zero for a host's own player, one the server does not have, or where the game does not serve.</summary>
    /// <param name="player">Who.</param>
    public NetStats StatsOf(NetPlayer player) => _network.IsServer && !player.IsNone ? _network.StatsOf(player.Id) : default;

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

    /// <summary>The messages of one kind players sent that arrived this frame, each with who sent it; in a fixed step, since the step before; none where the game does not serve.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    public NetServerMessages<T> Received<T>()
        where T : unmanaged, INetMessage => new(_network);

    /// <summary>Lets <paramref name="player"/> go, telling them so.</summary>
    /// <param name="player">Who.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void Kick(NetPlayer player)
    {
        _network.ThrowIfNotServing();
        _network.Kick(player);
    }

    /// <summary>
    /// Gives <paramref name="entity"/>, an entity with <see cref="Networked"/>, to <paramref name="player"/>, as its
    /// <see cref="Networked.Owner"/> says on every side: as the frame ends, or once the instance it is in is built.
    /// </summary>
    /// <param name="entity">
    /// An instance's top entity, such as <see cref="CommandBuffer.Instantiate"/> returns, a networked part of one, or a
    /// networked entity placed in a scene.
    /// </param>
    /// <param name="player">Whose it is; <see cref="NetPlayer.None"/> for nobody's.</param>
    /// <exception cref="InvalidOperationException">The game does not serve.</exception>
    public void SetOwner(ulong entity, NetPlayer player)
    {
        _network.ThrowIfNotServing();
        _network.Own(entity, player);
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

    /// <summary>Whether the server took this player this frame; in a fixed step, since the step before.</summary>
    public bool JustConnected => _network.JustConnected;

    /// <summary>Whether this player's connection ended this frame, in a fixed step since the step before: refused, let go, or the server gone; <see cref="DisconnectReason"/> says why.</summary>
    public bool JustDisconnected => _network.JustDisconnected;

    /// <summary>Why this player's connection ended; <see cref="NetLeaveReason.None"/> while it has not.</summary>
    public NetLeaveReason DisconnectReason { get; private set; }

    /// <summary>How this player's connection to its server is doing; all zero for a host's own player, whose messages never cross the network, or where the game plays on no server.</summary>
    public NetStats Stats => _network.IsClient && !_network.IsHost ? _network.StatsOf(0) : default;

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

    /// <summary>The messages of one kind the server sent that arrived this frame; in a fixed step, since the step before; none where the game plays on no server.</summary>
    /// <typeparam name="T">A struct marked <see cref="NetMessageAttribute"/>.</typeparam>
    public NetClientMessages<T> Received<T>()
        where T : unmanaged, INetMessage => new(_network);

    internal void Connected(NetPlayer player)
    {
        Player = player;
        IsConnected = true;
    }

    internal void Disconnected(NetLeaveReason reason)
    {
        IsConnected = false;
        DisconnectReason = reason;
    }

    internal void Reset()
    {
        IsConnected = false;
        Player = NetPlayer.None;
        DisconnectReason = NetLeaveReason.None;
    }
}

/// <summary>The messages of one kind a server received this frame, each with its sender: what <c>foreach</c> walks, allocating nothing.</summary>
/// <typeparam name="T">The message.</typeparam>
public readonly struct NetServerMessages<T>
    where T : unmanaged, INetMessage
{
    private readonly GameNetwork _network;

    internal NetServerMessages(GameNetwork network) => _network = network;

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
        public NetReceived<T> Current { get; private set; }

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
                    Current = new NetReceived<T>(new NetPlayer(BinaryPrimitives.ReadUInt64LittleEndian(_batch[(at + 1)..])), read);
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>The messages of one kind a player received this frame: what <c>foreach</c> walks, allocating nothing.</summary>
/// <typeparam name="T">The message.</typeparam>
public readonly struct NetClientMessages<T>
    where T : unmanaged, INetMessage
{
    private readonly GameNetwork _network;

    internal NetClientMessages(GameNetwork network) => _network = network;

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

    /// <summary>The game's network where something asked for it; null where nothing did.</summary>
    internal GameNetwork? NetworkIfAny => _network;

    /// <summary>Whether fixed steps are taken: by the frame loop's fixed clock, or by a step run with none.</summary>
    internal bool TakesFixedSteps { get; set; }

    /// <summary>
    /// The command buffer of the predicted system running, which <see cref="GameNetwork.Spawn"/> records into; null while
    /// none runs. A world's field, as predicted systems are fixed ones, which run one at a time.
    /// </summary>
    internal CommandBuffer? PredictedCommands { get; set; }
}
