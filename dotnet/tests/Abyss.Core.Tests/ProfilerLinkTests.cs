using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A built game's link to the editor's Profiler: connected to the address Build And Run gave it, it
/// records once the editor asks and sends its frames, the session's start first, and stops when the
/// editor closes the link; an address that is not a WebSocket's is no link.
/// </summary>
[Collection(ProfilerCollection.Name)]
public sealed class ProfilerLinkTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    /// <summary>The editor's side: a WebSocket server on this computer alone, taking one game.</summary>
    private sealed class Editor : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public Editor() => _listener.Start();

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>The game's connection, its upgrade answered by hand as the editor's server answers it, and the path it asked for.</summary>
        public async Task<(WebSocket Socket, string Path)> Accept(CancellationToken stop)
        {
            TcpClient client = await _listener.AcceptTcpClientAsync(stop);
            NetworkStream stream = client.GetStream();
            var head = new StringBuilder();
            byte[] one = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                Assert.Equal(1, await stream.ReadAsync(one, stop));
                head.Append((char)one[0]);
            }

            string[] lines = head.ToString().Split("\r\n");
            string key = lines.First(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))["Sec-WebSocket-Key:".Length..].Trim();
#pragma warning disable CA5350 // RFC 6455's handshake names SHA-1.
            string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
#pragma warning restore CA5350
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), stop);
            return (WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true }), lines[0].Split(' ')[1]);
        }

        public void Dispose() => _listener.Stop();
    }

    /// <summary>The kinds of the records in a message, in order, with each host record's game time.</summary>
    private static List<(byte Kind, ulong GameNs)> Records(byte[] message)
    {
        var records = new List<(byte, ulong)>();
        ReadOnlySpan<byte> rest = message;
        while (!rest.IsEmpty)
        {
            byte kind = rest[0];
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(rest[1..]);
            ReadOnlySpan<byte> body = rest.Slice(ProfileRecord.Header, length);
            records.Add((kind, kind == ProfileRecord.Host ? BinaryPrimitives.ReadUInt64LittleEndian(body[8..]) : 0));
            rest = rest[(ProfileRecord.Header + length)..];
        }

        return records;
    }

    /// <summary>
    /// The game connects at its own path, records nothing until the editor asks, then sends a
    /// message of whole records a frame: the session's start first, then its frames, each with the
    /// host's side and the game's time it was told. Once the editor closes the link the game plays
    /// on, recording no longer.
    /// </summary>
    [Fact]
    public async Task TheGameSendsItsFramesWhileTheEditorAsks()
    {
        using var editor = new Editor();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var messages = new List<byte[]>();
        string? path = null;
        Task editing = Task.Run(async () =>
        {
            (WebSocket socket, path) = await editor.Accept(timeout.Token);
            using (socket)
            {
                await socket.SendAsync(new[] { ProfilerLink.Recording }, WebSocketMessageType.Binary, endOfMessage: true, timeout.Token);
                byte[] buffer = new byte[1 << 20];
                while (!messages.SelectMany(Records).Any(record => record.Kind == ProfileRecord.Frame))
                {
                    int length = 0;
                    ValueWebSocketReceiveResult heard;
                    do
                    {
                        heard = await socket.ReceiveAsync(buffer.AsMemory(length), timeout.Token);
                        length += heard.Count;
                    }
                    while (!heard.EndOfMessage);

                    messages.Add(buffer[..length]);
                }

                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            }
        });

        using var world = World.Create();
        using var schedule = new Schedule(world);
        schedule.Add("CountSystems.Count", [], _ => { });
        using ProfilerLink link = Assert.IsType<ProfilerLink>(ProfilerLink.Start(world, schedule, $"ws://127.0.0.1:{editor.Port}/{Token}"));
        int after = 0;
        var clock = Stopwatch.StartNew();
        world.RunFrameLoop(delta =>
        {
            schedule.Run(delta);
            link.FrameEnded(0.5);
            return (editing.IsCompleted && ++after == 30) || clock.Elapsed > TimeSpan.FromSeconds(60);
        });

        await editing;
        Assert.Equal("/" + Token, path);
        List<(byte Kind, ulong GameNs)> records = [.. messages.SelectMany(Records)];
        Assert.Equal(ProfileRecord.Started, records[0].Kind);
        Assert.Contains(records, record => record.Kind == ProfileRecord.HostNames);
        Assert.All(records.Where(record => record.Kind == ProfileRecord.Host), record => Assert.Equal(500_000ul, record.GameNs));
        Assert.Contains(records, record => record.Kind == ProfileRecord.Host);
        Assert.Null(schedule.Timings);
    }

    /// <summary>A game given no address, or one that is not a WebSocket's, is not linked to the editor.</summary>
    [Fact]
    public void OnlyAWebSocketsAddressIsLinked()
    {
        using var world = World.Create();
        using var schedule = new Schedule(world);

        Assert.Null(ProfilerLink.Start(world, schedule, null));
        Assert.Null(ProfilerLink.Start(world, schedule, "http://127.0.0.1:52811/" + Token));
        Assert.Null(ProfilerLink.Start(world, schedule, "127.0.0.1:52811"));
    }

    /// <summary>The editor's address is the command line's <c>--profiler</c>; none without it.</summary>
    [Fact]
    public void TheAddressIsTheCommandLines()
    {
        Assert.Equal("ws://127.0.0.1:52811/" + Token, Abyss.Core.Player.ProfilerNamed(["--fullscreen", "--profiler", "ws://127.0.0.1:52811/" + Token]));
        Assert.Null(Abyss.Core.Player.ProfilerNamed(["--profiler"]));
        Assert.Null(Abyss.Core.Player.ProfilerNamed([]));
    }
}
