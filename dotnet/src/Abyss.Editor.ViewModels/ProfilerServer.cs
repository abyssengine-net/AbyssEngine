using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A built game connected to the editor's Profiler, which sends it its frames while the Profiler shows it.</summary>
/// <remarks>Its connection's own threads, except where a member says the interface's.</remarks>
public sealed class ProfiledGame
{
    private readonly Lock _gate = new();
    private Task _sent = Task.CompletedTask;
    private int _told = -1;
    private long _waiting;

    internal ProfiledGame(string token, string game, string platform, string device)
    {
        Token = token;
        Game = game;
        Platform = platform;
        Device = device;
    }

    /// <summary>The game's name, as its Player calls it.</summary>
    public string Game { get; }

    /// <summary>The platform it was built for, as the editor names it: <c>Android</c>.</summary>
    public string Platform { get; }

    /// <summary>What it plays on, <c>SM A165F</c> or <c>This PC</c>: what Build And Run knew as it started it, and the device once it found one.</summary>
    public string Device { get; set; }

    /// <summary>What the Profiler's list calls it: its device, then the game.</summary>
    public string Label => $"{Device} · {Game}";

    /// <summary>Whether it is connected now.</summary>
    public bool Connected => Socket is { State: WebSocketState.Open };

    /// <summary>The path of the address it connects at, its own.</summary>
    internal string Token { get; }

    /// <summary>Its connection, once it connected.</summary>
    internal WebSocket? Socket { get; set; }

    /// <summary>The records it sent, a message each, oldest first, until the interface thread reads them.</summary>
    internal ConcurrentQueue<byte[]> Received { get; } = new();

    /// <summary>How many bytes of <see cref="Received"/> wait to be read.</summary>
    internal long Waiting => Interlocked.Read(ref _waiting);

    /// <summary>Keeps a message it sent until it is read.</summary>
    internal void Keep(byte[] records)
    {
        Interlocked.Add(ref _waiting, records.Length);
        Received.Enqueue(records);
    }

    /// <summary>The oldest message not read yet; false for none.</summary>
    internal bool Take(out byte[] records)
    {
        if (!Received.TryDequeue(out records!))
        {
            return false;
        }

        Interlocked.Add(ref _waiting, -records.Length);
        return true;
    }

    /// <summary>
    /// Tells it what the Profiler asks of it, <see cref="ProfilerLink.Recording"/> and
    /// <see cref="ProfilerLink.TimingGpu"/>, where that changed: sent after what was sent before.
    /// Interface thread.
    /// </summary>
    internal void Ask(byte asked)
    {
        lock (_gate)
        {
            if (_told == asked || Socket is not { } socket)
            {
                return;
            }

            _told = asked;
            _sent = Send(socket, _sent, asked);
        }
    }

    private static async Task Send(WebSocket socket, Task before, byte asked)
    {
        try
        {
            await before.ConfigureAwait(false);
            await socket.SendAsync(new[] { asked }, WebSocketMessageType.Binary, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception gone) when (gone is WebSocketException or IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The game went; its connection ending says so.
        }
    }
}

/// <summary>
/// Where built games reach the editor's Profiler: a WebSocket server on this computer, which a game
/// Build And Run starts with the Profiler connects to at an address made for it alone,
/// <c>ws://127.0.0.1:52811/3f9c...</c>, to send its frames as the Profiler asks.
/// </summary>
/// <remarks>
/// <para>
/// It answers this computer alone, which a firewall asks nothing of: a desktop game, a page in its
/// browser, the iOS Simulator, and an Android phone, which adb gives this computer's port as its own.
/// An iPhone or an iPad reaches it at this computer's address on the network, which it then answers
/// too. A connection at any other path is refused, so nothing else on the computer or the network
/// reaches the Profiler.
/// </para>
/// <para>Each connection on threads of its own; <see cref="Expect"/> and <see cref="Games"/> from any.</para>
/// </remarks>
public sealed class ProfilerServer : IDisposable
{
    /// <summary>What names the address on a game's command line: <c>--profiler ws://127.0.0.1:52811/3f9c...</c>.</summary>
    public const string Option = ProfilerLink.Option;

    /// <summary>The most a game's message may be, and the most of its messages that may wait to be read.</summary>
    internal const int MostMessage = 16 << 20;

    private const string Source = "profiler";

    /// <summary>What RFC 6455 joins to a client's key to accept it, section 1.3.</summary>
    private const string Accepting = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>How many games may be waited for at once: those Build And Run started that never connected go first.</summary>
    private const int MostExpected = 16;

    private readonly Lock _gate = new();
    private readonly List<ProfiledGame> _expected = [];
    private readonly List<ProfiledGame> _games = [];
    private TcpListener? _listener;
    private CancellationTokenSource _stop = new();
    private bool _onNetwork;
    private int _port;
    private int _version;

    /// <summary>The games connected now, in the order they connected.</summary>
    public IReadOnlyList<ProfiledGame> Games
    {
        get
        {
            lock (_gate)
            {
                return [.. _games];
            }
        }
    }

    /// <summary>A number that changes each time a game connects or goes.</summary>
    public int Version => Volatile.Read(ref _version);

    /// <summary>The game Build And Run started last, which the Profiler shows once it connects; null for none.</summary>
    public ProfiledGame? Started { get; private set; }

    /// <summary>What a desktop game's device is called: this computer.</summary>
    public static string ThisComputer => OperatingSystem.IsWindows() ? "This PC" : OperatingSystem.IsMacOS() ? "This Mac" : "This computer";

    /// <summary>
    /// Waits for <paramref name="game"/>, built for <paramref name="platform"/>, to connect from
    /// <paramref name="device"/>: the address Build And Run gives it, its own, at this computer's
    /// address on the network where <paramref name="network"/>, as a device that cannot reach this
    /// computer's own; and the game, which <see cref="Started"/> is from now. Null where this
    /// computer has no address on a network, or no port could be listened on, which is said.
    /// </summary>
    /// <param name="game">The game's name.</param>
    /// <param name="platform">The platform it was built for, as the editor names it.</param>
    /// <param name="device">What it plays on, as far as is known yet.</param>
    /// <param name="network">Whether it plays on another device than this computer, which reaches this one over the network.</param>
    public (Uri Address, ProfiledGame Game)? Expect(string game, string platform, string device, bool network)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        ArgumentException.ThrowIfNullOrEmpty(platform);
        ArgumentException.ThrowIfNullOrEmpty(device);

        string host;
        if (network)
        {
            if (AddOnServer.ThisComputer() is not { } here)
            {
                Log.Write(LogSeverity.Warning, Source, $"{game} is not profiled: this computer has no address on a network for {device} to reach the editor's Profiler at");
                return null;
            }

            host = here.ToString();
        }
        else
        {
            host = IPAddress.Loopback.ToString();
        }

        int port;
        try
        {
            port = Listen(network);
        }
        catch (SocketException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"{game} is not profiled: the editor's Profiler could not listen for it: {refused.Message}");
            return null;
        }

        var expected = new ProfiledGame(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), game, platform, device);
        lock (_gate)
        {
            _expected.Add(expected);
            if (_expected.Count > MostExpected)
            {
                _expected.RemoveAt(0);
            }

            Started = expected;
        }

        return (new Uri($"ws://{host}:{port}/{expected.Token}"), expected);
    }

    /// <summary>Stops answering, and ends every game's connection: they play on, profiled no longer.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _stop.Cancel();
            _listener?.Stop();
            _listener = null;
            foreach (ProfiledGame game in _games)
            {
                game.Socket?.Abort();
            }

            _games.Clear();
            _expected.Clear();
            _version++;
        }
    }

    /// <summary>
    /// Listens where it does not yet, the network too where <paramref name="network"/>, on its port
    /// where it can; the port it listens on. One listening already goes on, its games with it.
    /// </summary>
    private int Listen(bool network)
    {
        lock (_gate)
        {
            if (_listener is not null && (_onNetwork || !network))
            {
                return _port;
            }

            TcpListener? listener = null;
            IPAddress on = network ? AddOnServer.Everywhere : IPAddress.Loopback;
            foreach (int port in _port == 0 ? [0] : (int[])[_port, 0])
            {
                try
                {
                    listener = new TcpListener(on, port);
                    listener.Start();
                    break;
                }
                catch (SocketException) when (port != 0)
                {
                    listener = null;
                }
            }

            // The connections the one before took stay; only it stops taking more.
            _listener?.Stop();
            _stop.Cancel();
            _stop = new CancellationTokenSource();
            _listener = listener!;
            _onNetwork = network;
            _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            CancellationToken stop = _stop.Token;
            TcpListener listening = _listener;
            _ = Task.Run(() => Serve(listening, stop));
            Log.Write(LogSeverity.Info, Source, $"the Profiler listens for built games on port {_port}{(network ? ", this computer's network too" : string.Empty)}");
            return _port;
        }
    }

    private async Task Serve(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
            }
            catch (Exception ended) when (ended is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => Answer(client), CancellationToken.None);
        }
    }

    /// <summary>A game's connection: the WebSocket's upgrade at its own path, then its messages kept until it goes.</summary>
    private async Task Answer(TcpClient client)
    {
        using (client)
        {
            ProfiledGame? game = null;
            try
            {
                NetworkStream stream = client.GetStream();
                string[] head = await AddOnServer.Head(stream, CancellationToken.None).ConfigureAwait(false);
                string? Header(string name) => head.Skip(1).FirstOrDefault(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();

                string? token = head.Length > 0 && head[0].Split(' ') is ["GET", string target, ..] ? target.TrimStart('/') : null;
                lock (_gate)
                {
                    game = _expected.FirstOrDefault(each => each.Token == token);
                    if (game is not null)
                    {
                        _expected.Remove(game);
                    }
                }

                if (game is null || Header("Sec-WebSocket-Key") is not { Length: > 0 } key
                    || !string.Equals(Header("Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase))
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")).ConfigureAwait(false);
                    game = null;
                    return;
                }

#pragma warning disable CA5350 // RFC 6455's handshake names SHA-1; it proves the server read the request, and secures nothing.
                string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + Accepting)));
#pragma warning restore CA5350
                await stream.WriteAsync(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n")).ConfigureAwait(false);

                using WebSocket socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(15) });
                lock (_gate)
                {
                    if (_stop.IsCancellationRequested && _listener is null)
                    {
                        return;
                    }

                    game.Socket = socket;
                    _games.Add(game);
                    _version++;
                }

                Log.Write(LogSeverity.Info, Source, $"{game.Label} is connected to the Profiler");
                await Receive(socket, game).ConfigureAwait(false);
            }
            catch (Exception ended) when (ended is IOException or SocketException or WebSocketException or ObjectDisposedException or OperationCanceledException)
            {
                // The game went, or the editor is closing.
            }
            finally
            {
                if (game is not null)
                {
                    bool gone;
                    lock (_gate)
                    {
                        gone = _games.Remove(game);
                        _version++;
                    }

                    if (gone)
                    {
                        Log.Write(LogSeverity.Info, Source, $"{game.Label} is no longer connected to the Profiler");
                    }
                }
            }
        }
    }

    /// <summary>Each message the game sends kept whole, until it closes; one too long, or too many waiting, ends it.</summary>
    private static async Task Receive(WebSocket socket, ProfiledGame game)
    {
        byte[] buffer = new byte[64 * 1024];
        int length = 0;
        while (true)
        {
            if (length == buffer.Length)
            {
                if (buffer.Length >= MostMessage)
                {
                    Log.Write(LogSeverity.Warning, Source, $"{game.Label} sent a message longer than {MostMessage >> 20} MB, which the Profiler does not read, so it is no longer connected");
                    return;
                }

                Array.Resize(ref buffer, buffer.Length * 2);
            }

            ValueWebSocketReceiveResult heard = await socket.ReceiveAsync(buffer.AsMemory(length), CancellationToken.None).ConfigureAwait(false);
            if (heard.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            length += heard.Count;
            if (!heard.EndOfMessage)
            {
                continue;
            }

            if (game.Waiting + length > MostMessage * 4L)
            {
                Log.Write(LogSeverity.Warning, Source, $"the Profiler reads {game.Label}'s frames slower than it sends them, so it is no longer connected");
                return;
            }

            game.Keep(buffer.AsSpan(0, length).ToArray());
            length = 0;
        }
    }
}
