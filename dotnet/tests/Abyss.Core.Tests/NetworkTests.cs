using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A line of chat: what a player says, and a number of the game's.</summary>
[NetMessage]
public partial struct TestChat
{
    /// <summary>What is said.</summary>
    public FixedText64 Text;

    /// <summary>A number of the game's.</summary>
    public int Number;
}

/// <summary>Where something moved to, sent maybe and in any order.</summary>
[NetMessage(Channel = NetChannel.Unreliable)]
public partial struct TestMoved
{
    /// <summary>Across.</summary>
    public float X;
}

/// <summary>Where something is, sent again and again: only the newest read.</summary>
[NetMessage(Channel = NetChannel.UnreliableSequenced)]
public partial struct TestWhere
{
    /// <summary>Across.</summary>
    public float X;
}

/// <summary>
/// The game's network as a game uses it: worlds in this process serving, hosting and joining over this machine's own
/// network, their frames run by hand as the engine's loop runs them, and messages crossing as structs.
/// </summary>
public sealed class NetworkTests
{
    /// <summary>An online project a game is linked to.</summary>
    private static readonly Guid Project = Guid.Parse("0193a5c2-7d1e-7f00-8a3b-1c2d3e4f5a6b");

    /// <summary>A key a relay gives a host.</summary>
    private static readonly byte[] HostKey = [.. Enumerable.Range(1, 16).Select(number => (byte)number)];

    private static World Game(string product = "Network Tests", Guid? onlineProject = null)
    {
        World world = World.Create();
        world.Application.Start(new PlayerSettings(), product, inEditor: false, onlineProject: onlineProject);
        return world;
    }

    /// <summary>
    /// Frames of every world, each reading what arrived, doing what <paramref name="each"/> does, and sending, until
    /// <paramref name="done"/> says so; five seconds at most.
    /// </summary>
    private static void Frames(World[] worlds, Func<bool> done, Action? each = null)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            foreach (World world in worlds)
            {
                world.Network.BeginFrame();
            }

            each?.Invoke();
            bool finished = done();
            foreach (World world in worlds)
            {
                world.Network.EndFrame();
            }

            if (finished)
            {
                return;
            }

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), "it never came");
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// A dedicated server and a player: the player joins, both are told, and messages cross as structs both ways - one
    /// to the server, read with who sent it, and one to everyone.
    /// </summary>
    [Fact]
    public void APlayerJoinsAndMessagesCrossBothWays()
    {
        using World server = Game();
        using World player = Game();
        server.Network.Serve(port: 0, maxPlayers: 4);
        Assert.True(server.Network.IsServer && !server.Network.IsClient && server.Network.Port > 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Assert.True(player.Network.Client.IsConnecting);

        var joined = new List<NetPlayer>();
        Frames([server, player], () => player.Network.Client.IsConnected && joined.Count == 1, () => joined.AddRange(server.Network.Server.Joined));
        NetPlayer me = player.Network.Client.Player;
        Assert.Equal([me], joined);
        Assert.Equal([me], server.Network.Server.Players);

        player.Network.Client.Send(new TestChat { Text = "hello", Number = 7 });
        var heard = new List<NetReceived<TestChat>>();
        Frames([server, player], () => heard.Count == 1, () =>
        {
            foreach (NetReceived<TestChat> line in server.Network.Server.Received<TestChat>())
            {
                heard.Add(line);
            }
        });
        Assert.Equal(me, heard[0].From);
        Assert.Equal(("hello", 7), (heard[0].Message.Text.ToString(), heard[0].Message.Number));

        server.Network.Server.SendToAll(new TestChat { Text = "welcome", Number = 1 });
        var told = new List<TestChat>();
        Frames([server, player], () => told.Count == 1, () =>
        {
            foreach (TestChat line in player.Network.Client.Received<TestChat>())
            {
                told.Add(line);
            }
        });
        Assert.Equal("welcome", told[0].Text.ToString());

        server.Network.Server.SendToAll(new TestWhere { X = 3f });
        var where = new List<TestWhere>();
        Frames([server, player], () => where.Count == 1, () => where.AddRange(Read(player.Network.Client.Received<TestWhere>())));
        Assert.Equal(3f, where[0].X);

        // Each side measures its round trip once what it sent is answered; the server has no connection to a player it lacks.
        Frames([server, player], () => server.Network.Server.StatsOf(me).RoundTripTime > 0f && player.Network.Client.Stats.RoundTripTime > 0f);
        Assert.True(player.Network.Client.Stats.BytesSentPerSecond > 0f);
        Assert.Equal(default, server.Network.Server.StatsOf(new NetPlayer(99)));
        Assert.Equal(default, server.Network.Client.Stats);
        Assert.Equal(default, player.Network.Server.StatsOf(me));
    }

    /// <summary>
    /// A host serves and plays at once: its own player joined and connected from the first frame, and what it and its
    /// server send each other arrives the next frame, never crossing the network; a player from elsewhere joins too.
    /// </summary>
    [Fact]
    public void AHostPlaysOnItsOwnServer()
    {
        using World host = Game();
        host.Network.Host(port: 0, maxPlayers: 4);
        Assert.True(host.Network.IsHost && host.Network.IsServer && host.Network.IsClient);

        host.Network.BeginFrame();
        NetPlayer own = host.Network.Client.Player;
        Assert.True(host.Network.Client.JustConnected);
        Assert.Equal([own], host.Network.Server.Joined.ToArray());
        host.Network.Client.Send(new TestChat { Text = "from the host" });
        host.Network.Server.Send(own, new TestChat { Text = "to the host" });
        host.Network.EndFrame();

        host.Network.BeginFrame();
        NetReceived<TestChat> heard = Assert.Single(Read(host.Network.Server.Received<TestChat>()));
        Assert.Equal((own, "from the host"), (heard.From, heard.Message.Text.ToString()));
        Assert.Equal("to the host", Assert.Single(Read(host.Network.Client.Received<TestChat>())).Text.ToString());
        Assert.Equal(default, host.Network.Client.Stats);
        Assert.Equal(default, host.Network.Server.StatsOf(own));
        host.Network.EndFrame();

        using World player = Game();
        player.Network.Join($"127.0.0.1:{host.Network.Port}");
        Frames([host, player], () => player.Network.Client.IsConnected);
        Assert.Equal(2, host.Network.Server.Players.Count);
    }

    /// <summary>A player of another version of the game - another Product - is refused, and told why.</summary>
    [Fact]
    public void APlayerOfAnotherVersionIsRefused()
    {
        using World server = Game("One Game");
        using World player = Game("Another Game");
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Assert.NotEqual(server.Network.Protocol, player.Network.Protocol);

        Frames([server, player], () => player.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.OtherVersion, player.Network.Client.DisconnectReason);
        Assert.Empty(server.Network.Server.Players);
    }

    /// <summary>
    /// A server given a key refuses a player with no token, and one whose token was made with another key, telling them
    /// why; a player with a token made with its key joins, the server reading the account and data the backend put in
    /// it. A token is good for one seat: the same token again is refused.
    /// </summary>
    [Fact]
    public void AServerWithAKeyTakesThePlayersItsTokensLetIn()
    {
        using World server = Game();
        using World stranger = Game();
        using World player = Game();
        NetKey key = NetKey.Generate();
        server.Network.Serve(port: 0, key: key);
        string address = $"127.0.0.1:{server.Network.Port}";

        stranger.Network.Join(address);
        Frames([server, stranger], () => stranger.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.TokenRefused, stranger.Network.Client.DisconnectReason);
        stranger.Network.Join(address, NetToken.Create(NetKey.Generate(), TimeSpan.FromMinutes(1), account: 7));
        Frames([server, stranger], () => stranger.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.TokenRefused, stranger.Network.Client.DisconnectReason);
        Assert.Empty(server.Network.Server.Players);

        NetToken token = NetToken.Create(key, TimeSpan.FromMinutes(1), account: 42, data: "red team"u8);
        NetToken handed = NetToken.FromBytes(token.ToArray());
        player.Network.Join(address, handed);
        Frames([server, player], () => player.Network.Client.IsConnected && server.Network.Server.Players.Count == 1);
        NetPlayer joined = server.Network.Server.Players[0];
        Assert.Equal(42UL, server.Network.Server.AccountOf(joined));
        Assert.Equal("red team"u8.ToArray(), server.Network.Server.TokenDataOf(joined).ToArray());
        Assert.Equal(0UL, server.Network.Server.AccountOf(new NetPlayer(99)));
        Assert.True(server.Network.Server.TokenDataOf(new NetPlayer(99)).IsEmpty);

        stranger.Network.Join(address, token);
        Frames([server, stranger, player], () => stranger.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.TokenRefused, stranger.Network.Client.DisconnectReason);
        Assert.Single(server.Network.Server.Players);
    }

    /// <summary>
    /// A key is <see cref="NetKey.Length"/> bytes, kept and given back as they were; a token expires when it was made to,
    /// carries <see cref="NetToken.MaxData"/> bytes at most, and is read back from its bytes alone. Neither shows its
    /// bytes as text.
    /// </summary>
    [Fact]
    public void KeysAndTokensAreCheckedAndKeptAsTheyAre()
    {
        NetKey key = NetKey.Generate();
        Assert.Equal(key.ToArray(), NetKey.FromBytes(key.ToArray()).ToArray());
        Assert.NotEqual(key.ToArray(), NetKey.Generate().ToArray());
        Assert.Throws<ArgumentException>(() => NetKey.FromBytes(new byte[31]));
        Assert.Equal("NetKey", key.ToString());

        DateTimeOffset before = DateTimeOffset.UtcNow;
        NetToken token = NetToken.Create(key, TimeSpan.FromMinutes(5));
        Assert.Equal(NetToken.Length, token.ToArray().Length);
        Assert.InRange(token.Expires, before.AddMinutes(5).AddSeconds(-1), DateTimeOffset.UtcNow.AddMinutes(5).AddSeconds(1));
        Assert.StartsWith("NetToken until ", token.ToString(), StringComparison.Ordinal);
        Assert.Equal(token.ToArray(), NetToken.FromBytes(token.ToArray()).ToArray());
        Assert.NotEqual(token.ToArray(), NetToken.Create(key, TimeSpan.FromMinutes(5)).ToArray());

        Assert.Equal(NetToken.Length, NetToken.Create(key, TimeSpan.FromSeconds(1), data: new byte[NetToken.MaxData]).ToArray().Length);
        Assert.Throws<ArgumentException>(() => NetToken.Create(key, TimeSpan.FromSeconds(1), data: new byte[NetToken.MaxData + 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => NetToken.Create(key, TimeSpan.Zero));
        Assert.Throws<FormatException>(() => NetToken.FromBytes(token.ToArray().AsSpan(1)));
        byte[] other = token.ToArray();
        other[0] = (byte)'X';
        Assert.Throws<FormatException>(() => NetToken.FromBytes(other));
    }

    /// <summary>Leaving is told the other side: a player that stops, and one the server kicks.</summary>
    [Fact]
    public void LeavingIsToldTheOtherSide()
    {
        using World server = Game();
        using World first = Game();
        using World second = Game();
        server.Network.Serve(port: 0);
        first.Network.Join($"127.0.0.1:{server.Network.Port}");
        second.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, first, second], () => first.Network.Client.IsConnected && second.Network.Client.IsConnected);

        NetPlayer leaving = first.Network.Client.Player;
        first.Network.Stop();
        Assert.False(first.Network.IsActive);
        var left = new List<NetLeft>();
        Frames([server, second], () => left.Count == 1, () => left.AddRange(server.Network.Server.Left));
        Assert.Equal(new NetLeft(leaving, NetLeaveReason.Left), left[0]);

        server.Network.Server.Kick(second.Network.Client.Player);
        Frames([server, second], () => second.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.Kicked, second.Network.Client.DisconnectReason);
        Assert.Empty(server.Network.Server.Players);
    }

    /// <summary>
    /// The fixed systems read what arrived once, in the first step after it arrived, whether the frames before took no
    /// step or a frame takes several; the frame's systems read it in the frame it arrived. Frames are run as the engine
    /// runs them: a frame's fixed steps, then its systems.
    /// </summary>
    [Fact]
    public void FixedStepsReadWhatArrivedOnceHoweverManyStepsAFrameTakes()
    {
        using World host = Game();
        using var schedule = new Schedule(host);
        var stepped = new List<int>();
        var framed = new List<int>();
        int joinedInSteps = 0;
        int connectedInSteps = 0;
        schedule.Fixed.Add("Read in steps", [host.Transform().Read()], context =>
        {
            foreach (NetReceived<TestChat> line in context.Network.Server.Received<TestChat>())
            {
                stepped.Add(line.Message.Number);
            }

            joinedInSteps += context.Network.Server.Joined.Length;
            connectedInSteps += context.Network.Client.JustConnected ? 1 : 0;
        });
        schedule.Add("Read in frames", [host.Transform().Read()], context =>
        {
            foreach (NetReceived<TestChat> line in context.Network.Server.Received<TestChat>())
            {
                framed.Add(line.Message.Number);
            }
        });

        void Frame(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                schedule.RunFixed(1f / 60f);
            }

            host.Network.BeginFrame();
            schedule.Run(1f / 60f);
            host.Network.EndFrame();
        }

        // Fixed systems run once the schedule has run a frame.
        Frame(steps: 0);
        Frame(steps: 1);
        host.Network.Host(port: 0);

        // Joined and connected in a frame of no step: read by the first step after.
        host.Network.Client.Send(new TestChat { Number = 1 });
        Frame(steps: 0);
        Assert.Equal((0, 0), (joinedInSteps, connectedInSteps));

        Frame(steps: 2);
        Assert.Equal((1, 1), (joinedInSteps, connectedInSteps));
        Assert.Equal([1], stepped);
        Assert.Equal([1], framed);

        host.Network.Client.Send(new TestChat { Number = 2 });
        Frame(steps: 0);
        host.Network.Client.Send(new TestChat { Number = 3 });
        Frame(steps: 0);
        Assert.Equal([1], stepped);
        Frame(steps: 3);
        Assert.Equal([1, 2, 3], stepped);
        Assert.Equal([1, 2, 3], framed);
        Assert.Equal((1, 1), (joinedInSteps, connectedInSteps));
    }

    /// <summary>A message is read as what it is, of the size it is: another kind arrived is not read as this one.</summary>
    [Fact]
    public void AMessageIsReadAsItsOwnKindAlone()
    {
        using World host = Game();
        host.Network.Host(port: 0);
        host.Network.BeginFrame();
        host.Network.Client.Send(new TestMoved { X = 2.5f });
        host.Network.Client.Send(new TestChat { Text = "chat" });
        host.Network.EndFrame();

        host.Network.BeginFrame();
        Assert.Equal(2.5f, Assert.Single(Read(host.Network.Server.Received<TestMoved>())).Message.X);
        Assert.Equal("chat", Assert.Single(Read(host.Network.Server.Received<TestChat>())).Message.Text.ToString());
        host.Network.EndFrame();
    }

    /// <summary>Reading a frame's messages allocates nothing, however many there are.</summary>
    [Fact]
    public void ReadingMessagesAllocatesNothing()
    {
        using World host = Game();
        host.Network.Host(port: 0);
        host.Network.BeginFrame();
        for (int number = 0; number < 50; number++)
        {
            host.Network.Client.Send(new TestChat { Number = number });
        }

        host.Network.EndFrame();
        host.Network.BeginFrame();
        int sum = 0;
        foreach (NetReceived<TestChat> warm in host.Network.Server.Received<TestChat>())
        {
            sum += warm.Message.Number;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (NetReceived<TestChat> line in host.Network.Server.Received<TestChat>())
        {
            sum += line.Message.Number;
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2 * 1225, sum);
        host.Network.EndFrame();
    }

    /// <summary>Sending as what the game is not is refused, saying so; reading as it is not reads nothing.</summary>
    [Fact]
    public void SendingAsWhatTheGameIsNotIsRefused()
    {
        using World world = Game();
        Assert.False(world.Network.IsActive);
        Assert.Throws<InvalidOperationException>(() => world.Network.Server.SendToAll(new TestChat()));
        Assert.Throws<InvalidOperationException>(() => world.Network.Client.Send(new TestChat()));
        Assert.Empty(Read(world.Network.Server.Received<TestChat>()));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.Serve(port: 70_000));
        AbyssException refused = Assert.Throws<AbyssException>(() => world.Network.Join("no such machine.invalid"));
        Assert.Equal(AbyssStatus.Network, refused.Status);
    }

    /// <summary>
    /// A host through a relay is asking it from the moment it hosts, before any frame, so what waits for the code is not
    /// told it hosts through none; it asks the relay for a game of its online project, is told the code the relay gives,
    /// which the game shows, and its key, and is told as the relay no longer has the game; stopping forgets it all. A
    /// relay of this test's own answers, on this computer.
    /// </summary>
    [Fact]
    public void AHostThroughARelayIsToldItsCode()
    {
        using var relay = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        using World host = Game(onlineProject: Project);
        host.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
        host.Network.Host(port: 0, relay: true);
        Assert.Equal((NetRelayStatus.Opening, null), (host.Network.Server.RelayStatus, host.Network.Server.JoinCode));

        Frames([host], () => relay.Available > 0);
        var from = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        byte[] open = relay.Receive(ref from);
        Assert.Equal((1, 96), (open[0], open.Length));
        Assert.Equal(Project.ToByteArray(bigEndian: true), open[6..22]);
        Assert.Equal(NetRelayStatus.Opening, host.Network.Server.RelayStatus);

        relay.Send([7, .. "K7Q2MX"u8, .. HostKey], from);
        Frames([host], () => host.Network.Server.JoinCode is not null);
        Assert.Equal(("K7Q2MX", NetRelayStatus.Open), (host.Network.Server.JoinCode, host.Network.Server.RelayStatus));
        Assert.Equal(Convert.ToHexStringLower(HostKey), host.Network.HostKey);

        relay.Send([11], from);
        Frames([host], () => host.Network.Server.RelayStatus == NetRelayStatus.Lost);
        Assert.Null(host.Network.Server.JoinCode);
        Assert.Null(host.Network.HostKey);

        host.Network.Stop();
        Assert.Equal(NetRelayStatus.None, host.Network.Server.RelayStatus);
    }

    /// <summary>
    /// A host whose game has a name lists it as its lobby once its relay gave it a code: what it says - its name, its
    /// properties, its players - with the key that proves the game is its; unchanged, it says nothing more, and its name
    /// emptied takes the lobby away. The lobby service is this test's own.
    /// </summary>
    [Fact]
    public void AHostListsItsLobbyOnceItsRelayGaveItACode()
    {
        var service = new LobbyService();
        NetLobbies.Http = new HttpClient(service);
        using var relay = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        using World host = Game(onlineProject: Project);
        host.Network.Server.Lobby.Name = "Alice's game";
        host.Network.Server.Lobby["mode"] = "coop";
        host.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
        host.Network.Host(port: 0, maxPlayers: 4, relay: true);
        Frames([host], () => relay.Available > 0);
        var from = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        relay.Receive(ref from);
        Assert.Empty(service.Asked);

        relay.Send([7, .. "K7Q2MX"u8, .. HostKey], from);
        Frames([host], () => host.Network.Server.Lobby.IsOpen);
        Asked said = Assert.Single(service.Asked);
        Assert.Equal(("PUT", "/api/v1/lobbies/K7Q2MX", Convert.ToHexStringLower(HostKey)), (said.Method, said.Path, said.Key));
        using (var body = System.Text.Json.JsonDocument.Parse(said.Body!))
        {
            System.Text.Json.JsonElement root = body.RootElement;
            Assert.Equal(Project.ToString("D"), root.GetProperty("project").GetString());
            Assert.Equal(Convert.ToHexStringLower(HostKey), root.GetProperty("hostKey").GetString());
            Assert.Equal(host.Network.Protocol.ToString("x16"), root.GetProperty("protocol").GetString());
            Assert.Equal("Alice's game", root.GetProperty("name").GetString());
            Assert.True(root.GetProperty("listed").GetBoolean());
            Assert.Equal((1, 4), (root.GetProperty("players").GetInt32(), root.GetProperty("maxPlayers").GetInt32()));
            Assert.Equal("coop", root.GetProperty("properties").GetProperty("mode").GetString());
        }

        // The same said every frame changes nothing, and is not sent again.
        int frames = 0;
        Frames([host], () => ++frames == 20, () =>
        {
            host.Network.Server.Lobby.Name = "Alice's game";
            host.Network.Server.Lobby["mode"] = "coop";
        });
        Assert.Single(service.Asked);

        host.Network.Server.Lobby.Name = "  ";
        Frames([host], () => !host.Network.Server.Lobby.IsOpen);
        Assert.Equal(("DELETE", "/api/v1/lobbies/K7Q2MX"), (service.Asked[^1].Method, service.Asked[^1].Path));
    }

    /// <summary>
    /// A host's lobby the lobby service refused - said a moment before the relay told the service of the game - is said
    /// again a moment later, the log told of a refusal once it repeats. Its name emptied, the lobby is taken away until the
    /// service says it no longer has it.
    /// </summary>
    [Fact]
    public void AHostSaysItsLobbyAgainAMomentAfterItWasRefused()
    {
        // Two refusals, the lobby kept, then a lobby the service no longer has.
        int calls = 0;
        var service = new LobbyService
        {
            Answer = _ => Interlocked.Increment(ref calls) == 3 ? (HttpStatusCode.NoContent, string.Empty) : (HttpStatusCode.NotFound, "{}"),
        };
        NetLobbies.Http = new HttpClient(service);
        TimeSpan retry = NetHostedLobby.RetryAfter;
        NetHostedLobby.RetryAfter = TimeSpan.FromMilliseconds(50);
        try
        {
            LogReader reader = LogReader.FromNow();
            using var relay = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using World host = Game(onlineProject: Project);
            host.Network.Server.Lobby.Name = "Alice's game";
            host.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
            host.Network.Host(port: 0, maxPlayers: 4, relay: true);
            Frames([host], () => relay.Available > 0);
            var from = new IPEndPoint(IPAddress.Any, 0);
            relay.Receive(ref from);
            relay.Send([7, .. "K7Q2MX"u8, .. HostKey], from);

            Frames([host], () => host.Network.Server.Lobby.IsOpen);
            Assert.Equal(["PUT", "PUT", "PUT"], service.Asked.Select(asked => asked.Method));
            List<LogEntry> said = [];
            reader.Read(said);
            Assert.Single(said, entry => entry.Severity == LogSeverity.Warning && entry.Source == "lobbies");

            host.Network.Server.Lobby.Name = string.Empty;
            Frames([host], () => !host.Network.Server.Lobby.IsOpen);
            int frames = 0;
            Frames([host], () => ++frames == 20, () => Thread.Sleep(5));
            Assert.Equal(["PUT", "PUT", "PUT", "DELETE"], service.Asked.Select(asked => asked.Method));
        }
        finally
        {
            NetHostedLobby.RetryAfter = retry;
        }
    }

    /// <summary>
    /// A host's lobby takes a name, keys and values of the lengths the lobby service keeps, and so many properties, and
    /// refuses more.
    /// </summary>
    [Fact]
    public void ALobbyRefusesWhatTheServiceWouldNotKeep()
    {
        using World host = Game(onlineProject: Project);
        NetHostedLobby lobby = host.Network.Server.Lobby;
        lobby.Name = new string('n', NetLobby.NameLength);
        Assert.Throws<ArgumentException>(() => lobby.Name = new string('n', NetLobby.NameLength + 1));
        Assert.Throws<ArgumentException>(() => lobby["a b"] = "x");
        Assert.Throws<ArgumentException>(() => lobby[new string('k', NetLobby.KeyLength + 1)] = "x");
        Assert.Throws<ArgumentException>(() => lobby["mode"] = new string('v', NetLobby.ValueLength + 1));
        for (int number = 0; number < NetLobby.MostProperties; number++)
        {
            lobby[$"key{number}"] = "x";
        }

        Assert.Throws<ArgumentException>(() => lobby["one.more"] = "x");
        lobby["key0"] = null;
        lobby["one.more"] = "x";
        Assert.Equal(NetLobby.MostProperties, lobby.Properties.Count);
    }

    /// <summary>
    /// Players list a game's lobbies of their version, filtered on properties; find one by its code, written as a person
    /// might; and join the first with room. A game linked to no online project has no lobbies to find.
    /// </summary>
    [Fact]
    public async Task PlayersListLobbiesFindOneByItsCodeAndJoinOneWithRoom()
    {
        const string Full = """{"code":"FULL22","name":"Full","players":4,"maxPlayers":4,"properties":{}}""";
        const string Alice = """{"code":"K7Q2MX","name":"Alice's game","players":2,"maxPlayers":4,"properties":{"mode":"coop"}}""";
        var service = new LobbyService
        {
            Answer = path => path switch
            {
                _ when path.StartsWith("/api/v1/lobbies?", StringComparison.Ordinal) => (HttpStatusCode.OK, $"[{Full},{Alice}]"),
                _ when path.StartsWith("/api/v1/lobbies/K7Q2MX?", StringComparison.Ordinal) => (HttpStatusCode.OK, Alice),
                _ => (HttpStatusCode.NotFound, "{}"),
            },
        };
        NetLobbies.Http = new HttpClient(service);
        using World player = Game(onlineProject: Project);

        NetLobbyListResult result = await player.Network.Lobbies.List(new Dictionary<string, string> { ["mode"] = "co op" });
        Assert.Null(result.Failure);
        IReadOnlyList<NetLobby> listed = result.Lobbies;
        Assert.Equal(["FULL22", "K7Q2MX"], listed.Select(lobby => lobby.Code));
        Assert.Equal(
            $"/api/v1/lobbies?project={Project:D}&protocol={player.Network.Protocol:x16}&property=mode%3Aco%20op",
            service.Asked[0].Path);
        Assert.Equal((false, true, "coop"), (listed[0].HasRoom, listed[1].HasRoom, listed[1].Properties["mode"]));

        NetLobby? found = (await player.Network.Lobbies.Find("k7q-2mx")).Lobby;
        Assert.Equal(("Alice's game", 2, 4), (found!.Name, found.Players, found.MaxPlayers));
        Assert.Equal(new NetLobbyResult(null), await player.Network.Lobbies.Find("ZZZZZZ"));

        using var relay = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        player.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
        NetLobby? joined = (await player.Network.Lobbies.QuickJoin()).Lobby;
        Assert.Equal("K7Q2MX", joined!.Code);
        Assert.True(player.Network.Client.IsConnecting);
        player.Network.Stop();
    }

    /// <summary>
    /// A list, a find or a quick join the lobbies cannot answer says why, rather than throwing: a game linked to no online
    /// project, a service that could not be reached, one that refused - busy, or asked too often, can be asked again - and
    /// an answer that is no lobby, such as a network's sign-in page. A quick join that failed joins nothing.
    /// </summary>
    [Fact]
    public async Task ListsAndFindsTheLobbiesCannotAnswerSayWhy()
    {
        var answers = new Queue<Func<(HttpStatusCode, string)>>();
        var service = new LobbyService { Answer = _ => answers.Dequeue()() };
        NetLobbies.Http = new HttpClient(service);
        using World player = Game(onlineProject: Project);

        answers.Enqueue(() => throw new HttpRequestException("no network"));
        NetLobbyListResult unreached = await player.Network.Lobbies.List();
        Assert.Equal((NetLobbyError.NotConnected, true), (unreached.Failure!.Error, unreached.Failure.CanRetry));
        Assert.Empty(unreached.Lobbies);

        answers.Enqueue(() => (HttpStatusCode.TooManyRequests, "{}"));
        NetLobbyFailure? busy = (await player.Network.Lobbies.Find("K7Q2MX")).Failure;
        Assert.Equal((NetLobbyError.Refused, true, "the lobby service answered 429"), (busy!.Error, busy.CanRetry, busy.Message));

        answers.Enqueue(() => (HttpStatusCode.BadRequest, "{}"));
        NetLobbyFailure? refused = (await player.Network.Lobbies.List()).Failure;
        Assert.Equal((NetLobbyError.Refused, false), (refused!.Error, refused.CanRetry));

        // A list the service has no such page of is no list.
        answers.Enqueue(() => (HttpStatusCode.NotFound, "{}"));
        Assert.Equal(NetLobbyError.Refused, (await player.Network.Lobbies.List()).Failure?.Error);

        answers.Enqueue(() => (HttpStatusCode.OK, "<html>Sign in to the hotel's network</html>"));
        Assert.Equal(NetLobbyError.Refused, (await player.Network.Lobbies.List()).Failure?.Error);
        answers.Enqueue(() => (HttpStatusCode.OK, """{"code":"K7Q2MX"}"""));
        Assert.Equal(NetLobbyError.Refused, (await player.Network.Lobbies.Find("K7Q2MX")).Failure?.Error);

        answers.Enqueue(() => throw new HttpRequestException("no network"));
        NetLobbyResult quick = await player.Network.Lobbies.QuickJoin();
        Assert.Equal((null, NetLobbyError.NotConnected), (quick.Lobby, quick.Failure?.Error));
        Assert.False(player.Network.IsActive);
        Assert.Empty(answers);

        using World unlinked = Game();
        int asked = service.Asked.Count;
        Assert.Equal(NetLobbyError.NoProject, (await unlinked.Network.Lobbies.List()).Failure?.Error);
        Assert.Equal(NetLobbyError.NoProject, (await unlinked.Network.Lobbies.Find("K7Q2MX")).Failure?.Error);
        Assert.Equal(NetLobbyError.NoProject, (await unlinked.Network.Lobbies.QuickJoin()).Failure?.Error);
        Assert.Equal(asked, service.Asked.Count);
    }

    /// <summary>
    /// A player joining by a code asks the relay for its game, the code written as the relay reads it however the player
    /// typed it; a code of no game ends the join at once, saying so. What is no code is refused before anything starts.
    /// </summary>
    [Fact]
    public void APlayerJoiningByACodeOfNoGameIsTold()
    {
        using var relay = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        using World player = Game();
        Assert.Throws<ArgumentException>(() => player.Network.JoinByCode("ABC"));
        Assert.Throws<ArgumentException>(() => player.Network.JoinByCode("K7Q2M0"));
        Assert.Throws<ArgumentException>(() => player.Network.JoinByCode(" "));
        Assert.False(player.Network.IsActive);

        player.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
        player.Network.JoinByCode("k7q-2mx");
        Assert.True(player.Network.Client.IsConnecting);
        Frames([player], () => relay.Available > 0);
        var from = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        byte[] join = relay.Receive(ref from);
        Assert.Equal((2, "K7Q2MX"), (join[0], System.Text.Encoding.ASCII.GetString(join, 6, 6)));

        relay.Send([9, 1], from);
        bool ended = false;
        Frames([player], () => ended, () => ended = player.Network.Client.JustDisconnected);
        Assert.Equal(NetLeaveReason.NoSuchGame, player.Network.Client.DisconnectReason);
    }

    /// <summary>What the network is doing, and how a connection is, cross as records laid out as the engine writes them (<c>abyss_ffi::net</c>'s own test).</summary>
    [Fact]
    public unsafe void TheRecordsAreLaidOutAsTheEngineWritesThem()
    {
        Assert.Equal(24, sizeof(NativeNetState));
        Assert.Equal(8, (int)Marshal.OffsetOf<NativeNetState>(nameof(NativeNetState.Player)));
        Assert.Equal(16, (int)Marshal.OffsetOf<NativeNetState>(nameof(NativeNetState.Players)));
        Assert.Equal(20, (int)Marshal.OffsetOf<NativeNetState>(nameof(NativeNetState.Relay)));
        Assert.Equal(20, sizeof(NativeNetStats));
        Assert.Equal(12, (int)Marshal.OffsetOf<NativeNetStats>(nameof(NativeNetStats.ReceivedPerSecond)));
        Assert.Equal(16, (int)Marshal.OffsetOf<NativeNetStats>(nameof(NativeNetStats.Corrections)));
    }

    private static List<NetReceived<T>> Read<T>(NetServerMessages<T> messages)
        where T : unmanaged, INetMessage
    {
        var read = new List<NetReceived<T>>();
        foreach (NetReceived<T> message in messages)
        {
            read.Add(message);
        }

        return read;
    }

    private static List<T> Read<T>(NetClientMessages<T> messages)
        where T : unmanaged, INetMessage
    {
        var read = new List<T>();
        foreach (T message in messages)
        {
            read.Add(message);
        }

        return read;
    }
}

/// <summary>A request the lobby service was sent: its method, its path and query, the host's key it carried, and its body.</summary>
internal sealed record Asked(string Method, string Path, string? Key, string? Body);

/// <summary>The engine's lobby service as a test answers it, on no network: each request kept, each answered as the test says.</summary>
internal sealed class LobbyService : HttpMessageHandler
{
    private readonly List<Asked> _asked = [];

    /// <summary>The requests sent, in order.</summary>
    public IReadOnlyList<Asked> Asked
    {
        get
        {
            lock (_asked)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>The answer to a request of a path and query: its status and its JSON. No content for each, unless it says.</summary>
    public Func<string, (HttpStatusCode Status, string Json)>? Answer { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        string? key = request.Headers.TryGetValues("Abyss-Host-Key", out IEnumerable<string>? keys) ? keys.Single() : null;
        string path = request.RequestUri!.PathAndQuery;
        lock (_asked)
        {
            _asked.Add(new Asked(request.Method.Method, path, key, body));
        }

        if (Answer is null)
        {
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        (HttpStatusCode status, string json) = Answer(path);
        return new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    }
}
