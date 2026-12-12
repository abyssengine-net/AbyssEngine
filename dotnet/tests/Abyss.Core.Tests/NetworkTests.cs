using System.Diagnostics;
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
    private static World Game(string product = "Network Tests")
    {
        World world = World.Create();
        world.Application.Start(new PlayerSettings(), product, inEditor: false);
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
        var heard = new List<Received<TestChat>>();
        Frames([server, player], () => heard.Count == 1, () =>
        {
            foreach (Received<TestChat> line in server.Network.Server.Received<TestChat>())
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
        Frames([server, player], () => server.Network.Server.Stats(me).RoundTripTime > 0f && player.Network.Client.Stats.RoundTripTime > 0f);
        Assert.True(player.Network.Client.Stats.BytesSentPerSecond > 0f);
        Assert.Equal(default, server.Network.Server.Stats(new NetPlayer(99)));
        Assert.Equal(default, server.Network.Client.Stats);
        Assert.Equal(default, player.Network.Server.Stats(me));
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
        Received<TestChat> heard = Assert.Single(Read(host.Network.Server.Received<TestChat>()));
        Assert.Equal((own, "from the host"), (heard.From, heard.Message.Text.ToString()));
        Assert.Equal("to the host", Assert.Single(Read(host.Network.Client.Received<TestChat>())).Text.ToString());
        Assert.Equal(default, host.Network.Client.Stats);
        Assert.Equal(default, host.Network.Server.Stats(own));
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
            foreach (Received<TestChat> line in context.Network.Server.Received<TestChat>())
            {
                stepped.Add(line.Message.Number);
            }

            joinedInSteps += context.Network.Server.Joined.Length;
            connectedInSteps += context.Network.Client.JustConnected ? 1 : 0;
        });
        schedule.Add("Read in frames", [host.Transform().Read()], context =>
        {
            foreach (Received<TestChat> line in context.Network.Server.Received<TestChat>())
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
        foreach (Received<TestChat> warm in host.Network.Server.Received<TestChat>())
        {
            sum += warm.Message.Number;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (Received<TestChat> line in host.Network.Server.Received<TestChat>())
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
    /// A host through a relay asks it for a game, is told the code the relay gives, which the game shows, and is told as
    /// the relay no longer has the game; stopping forgets it all. A relay of this test's own answers, on this computer.
    /// </summary>
    [Fact]
    public void AHostThroughARelayIsToldItsCode()
    {
        using var relay = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        using World host = Game();
        host.Network.RelayAddress = relay.Client.LocalEndPoint!.ToString();
        host.Network.Host(port: 0, relay: true);
        Assert.Null(host.Network.Server.JoinCode);

        Frames([host], () => relay.Available > 0);
        var from = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        byte[] open = relay.Receive(ref from);
        Assert.Equal((1, 96), (open[0], open.Length));
        Assert.Equal(NetRelayStatus.Opening, host.Network.Server.Relay);

        relay.Send([7, .. "K7Q2MX"u8], from);
        Frames([host], () => host.Network.Server.JoinCode is not null);
        Assert.Equal(("K7Q2MX", NetRelayStatus.Open), (host.Network.Server.JoinCode, host.Network.Server.Relay));

        relay.Send([11], from);
        Frames([host], () => host.Network.Server.Relay == NetRelayStatus.Lost);
        Assert.Null(host.Network.Server.JoinCode);

        host.Network.Stop();
        Assert.Equal(NetRelayStatus.None, host.Network.Server.Relay);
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
        Assert.Equal(16, sizeof(NativeNetStats));
        Assert.Equal(12, (int)Marshal.OffsetOf<NativeNetStats>(nameof(NativeNetStats.ReceivedPerSecond)));
    }

    private static List<Received<T>> Read<T>(ServerMessages<T> messages)
        where T : unmanaged, INetMessage
    {
        var read = new List<Received<T>>();
        foreach (Received<T> message in messages)
        {
            read.Add(message);
        }

        return read;
    }

    private static List<T> Read<T>(ClientMessages<T> messages)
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
