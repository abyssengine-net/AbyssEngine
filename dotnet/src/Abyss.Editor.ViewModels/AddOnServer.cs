using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The editor's add-on server: a folder (the game's <c>builds</c>) served at
/// <c>http://127.0.0.1:8790/</c>, as a host serves a game's add-ons and web build, so they can be
/// tried before uploading; to this computer only, or to the network too, where a phone or another
/// computer reaches it at this computer's address. Build And Run points the game at it.
/// </summary>
/// <remarks>
/// <para>
/// It behaves like a host: a range request gets the rest of the file, so an interrupted download
/// resumes; a browser caches each file and revalidates on each visit, answered 304 when unchanged; and
/// add-on lists are never cached, so a new add-on is seen at once. A folder request returns its
/// <c>index.html</c>, a web build's page.
/// </para>
/// <para>
/// It is throttled to <see cref="Speed"/> bytes a second, like a weak connection, so a download's
/// progress bar can be watched. Each request is logged.
/// </para>
/// </remarks>
public sealed class AddOnServer : IDisposable
{
    /// <summary>The port it answers on where it is free; the next free after it otherwise.</summary>
    public const int PreferredPort = 8790;

    private const string Source = "add-on server";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".wasm"] = "application/wasm",
        [".json"] = "application/json",
        [".txt"] = "text/plain; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".png"] = "image/png",
        [".ico"] = "image/x-icon",
    };

    private readonly Lock _gate = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _stop;
    private string _root = string.Empty;
    private long _speed;

    /// <summary>Whether it answers.</summary>
    public bool Running => _listener is not null;

    /// <summary>Where it answers this computer, <c>http://127.0.0.1:8790/</c>; null while it does not.</summary>
    public Uri? Address { get; private set; }

    /// <summary>Whether it answers the network too, not this computer alone.</summary>
    public bool OnNetwork { get; private set; }

    /// <summary>
    /// Where every server of this process listens as it answers the network: every address of this computer's. This
    /// computer's own address keeps them from the network, which a firewall asks nothing of: what the editor's tests
    /// listen on.
    /// </summary>
    internal static IPAddress Everywhere { get; set; } = IPAddress.Any;

    /// <summary>
    /// Where a phone or another computer reaches it, at this computer's address on the network:
    /// <c>http://192.168.1.20:8790/</c>; null while it answers this computer alone, or this computer
    /// has no address on a network.
    /// </summary>
    public Uri? NetworkAddress { get; private set; }

    /// <summary>The folder it serves.</summary>
    public string Root
    {
        get
        {
            lock (_gate)
            {
                return _root;
            }
        }

        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_gate)
            {
                _root = value.Length == 0 ? value : Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
            }
        }
    }

    /// <summary>How many bytes a second it sends a file <see cref="Slows"/> names at, as a weak connection does; 0 as fast as it can.</summary>
    public long Speed
    {
        get => Interlocked.Read(ref _speed);
        set => Interlocked.Exchange(ref _speed, Math.Max(0, value));
    }

    /// <summary>Whether a file, by its whole path, is sent at <see cref="Speed"/>: every one, unless told otherwise.</summary>
    public Func<string, bool> Slows { get; set; } = _ => true;

    /// <summary>
    /// Serves <paramref name="root"/> from now on, answering on <see cref="PreferredPort"/>, or the
    /// next free port, where it does not already; the network too where <paramref name="network"/>,
    /// which one answering this computer alone is started again for, on its port where it can.
    /// One answering the network goes on doing so.
    /// </summary>
    /// <param name="root">The folder served.</param>
    /// <param name="network">Whether a phone or another computer on the network reaches it too: the first time, a firewall may ask whether the editor may take connections.</param>
    /// <exception cref="SocketException">No port near it is free.</exception>
    public void Start(string root, bool network = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);

        Root = root;
        int preferred = PreferredPort;
        if (_listener is not null)
        {
            if (OnNetwork || !network)
            {
                return;
            }

            preferred = Address!.Port;
            Stop();
        }

        IPAddress on = network ? Everywhere : IPAddress.Loopback;
        TcpListener? listener = null;
        foreach (int port in Enumerable.Range(PreferredPort, 20).Prepend(preferred).Distinct())
        {
            if (Answered(port))
            {
                continue;
            }

            try
            {
                listener = new TcpListener(on, port);
                listener.Start();
                break;
            }
            catch (SocketException)
            {
                listener = null;
            }
        }

        if (listener is null)
        {
            listener = new TcpListener(on, 0);
            listener.Start();
        }

        _listener = listener;
        _stop = new CancellationTokenSource();
        int answers = ((IPEndPoint)listener.LocalEndpoint).Port;
        Address = new Uri($"http://127.0.0.1:{answers}/");
        OnNetwork = network;
        NetworkAddress = network && ThisComputer() is { } here ? new Uri($"http://{here}:{answers}/") : null;
        Log.Write(LogSeverity.Info, Source, NetworkAddress is { } reached
            ? $"serving {Root} at {Address}, and to the network at {reached}"
            : $"serving {Root} at {Address}{(network ? ", and to the network, though this computer has no address on one" : string.Empty)}");
        CancellationToken stop = _stop.Token;
        _ = Task.Run(() => Serve(listener, stop));
    }

    /// <summary>
    /// Whether something on this computer answers <paramref name="port"/> already: a macOS or a
    /// Linux lets one server listen on every address and another on 127.0.0.1 alike, at one port,
    /// and this computer's requests then reach the one on 127.0.0.1, so a port only bound to is not
    /// one that is free.
    /// </summary>
    private static bool Answered(int port)
    {
        using var probe = new TcpClient();
        try
        {
            return probe.ConnectAsync(IPAddress.Loopback, port).Wait(TimeSpan.FromMilliseconds(250));
        }
        catch (AggregateException)
        {
            return false;
        }
    }

    /// <summary>
    /// This computer's address on its network, which a phone on it reaches: an IPv4 address of a
    /// network that is up, not a loopback's or a tunnel's, one with a way out (a gateway) first, as
    /// a VPN's or a virtual machine's adapter has none; null where there is none.
    /// </summary>
    public static IPAddress? ThisComputer()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(each => each.OperationalStatus == OperationalStatus.Up
                    && each.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(each => each.GetIPProperties())
                .SelectMany(properties => properties.UnicastAddresses
                    .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address)
                        && !unicast.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    .Select(unicast => (unicast.Address, OutOf: properties.GatewayAddresses.Any(gateway => !gateway.Address.Equals(IPAddress.Any)))))
                .OrderByDescending(each => each.OutOf)
                .Select(each => each.Address)
                .FirstOrDefault();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    /// <summary>Stops answering.</summary>
    public void Stop()
    {
        if (_listener is not { } listener)
        {
            return;
        }

        _stop?.Cancel();
        listener.Stop();
        _listener = null;
        _stop?.Dispose();
        _stop = null;
        Log.Write(LogSeverity.Info, Source, $"stopped serving at {Address}");
        Address = null;
        NetworkAddress = null;
        OnNetwork = false;
    }

    /// <summary>Stops answering, as <see cref="Stop"/> does.</summary>
    public void Dispose() => Stop();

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

            _ = Task.Run(() => Answer(client, stop), stop);
        }
    }

    /// <summary>Answers one request, the connection closed after it.</summary>
    private async Task Answer(TcpClient client, CancellationToken stop)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                string[] head = await Head(stream, stop).ConfigureAwait(false);
                if (head.Length == 0 || head[0].Split(' ') is not [string method, string target, ..] || method is not ("GET" or "HEAD"))
                {
                    await Send(stream, "405 Method Not Allowed", [], stop).ConfigureAwait(false);
                    return;
                }

                string? Header(string name) => head.Skip(1).FirstOrDefault(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();

                string root = Root;
                string relative = Uri.UnescapeDataString(target.Split('?', 2)[0]).TrimStart('/');
                string file = Path.GetFullPath(Path.Combine(root, relative));
                if (Directory.Exists(file))
                {
                    file = Path.Combine(file, "index.html");
                }

                bool inside = root.Length > 0 && (file.StartsWith(root + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                if (!inside || !File.Exists(file))
                {
                    Log.Write(LogSeverity.Info, Source, $"{method} {target}: not found");
                    await Send(stream, "404 Not Found", [], stop).ConfigureAwait(false);
                    return;
                }

                // As a host does: kept by the browser and asked again on each visit, but a list of
                // add-ons never kept, so a new add-on is seen at once.
                var info = new FileInfo(file);
                string tag = $"\"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}\"";
                bool listed = Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase);
                string keep = listed ? "no-store" : "no-cache";
                if (!listed && Header("If-None-Match") == tag)
                {
                    Log.Write(LogSeverity.Info, Source, $"{method} {target}: not changed");
                    await Send(stream, "304 Not Modified", [("ETag", tag), ("Cache-Control", keep)], stop).ConfigureAwait(false);
                    return;
                }

                long from = Header("Range") is { } range && range.StartsWith("bytes=", StringComparison.Ordinal) && range.EndsWith('-')
                    && long.TryParse(range[6..^1], NumberStyles.None, CultureInfo.InvariantCulture, out long asked)
                    ? Math.Min(asked, info.Length)
                    : 0;
                List<(string, string)> headers =
                [
                    ("Content-Type", Types.TryGetValue(Path.GetExtension(file), out string? type) ? type : "application/octet-stream"),
                    ("Content-Length", (info.Length - from).ToString(CultureInfo.InvariantCulture)),
                    ("Accept-Ranges", "bytes"),
                    ("Cache-Control", keep),
                    ("ETag", tag),
                    ("Access-Control-Allow-Origin", "*"),
                ];
                if (from > 0)
                {
                    headers.Add(("Content-Range", $"bytes {from}-{info.Length - 1}/{info.Length}"));
                }

                await Send(stream, from > 0 ? "206 Partial Content" : "200 OK", headers, stop).ConfigureAwait(false);
                Log.Write(LogSeverity.Info, Source, $"{method} {target}{(from > 0 ? $" from byte {from:N0}" : string.Empty)}: {(info.Length - from) / 1048576.0:F1} MB");
                if (method == "HEAD")
                {
                    return;
                }

                await using FileStream read = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                read.Seek(from, SeekOrigin.Begin);
                await Sent(read, stream, Slows(file), stop).ConfigureAwait(false);
            }
            catch (Exception ended) when (ended is IOException or SocketException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)
            {
                // The game went, or the server stopped.
            }
        }
    }

    /// <summary>Sends a file's bytes, as fast as it can, or, <paramref name="slowed"/>, at <see cref="Speed"/> a slice every 50 ms.</summary>
    private async Task Sent(Stream read, Stream stream, bool slowed, CancellationToken stop)
    {
        byte[] buffer = new byte[81920];
        while (true)
        {
            long speed = slowed ? Speed : 0;
            int slice = speed == 0 ? buffer.Length : (int)Math.Clamp(speed / 20, 1, buffer.Length);
            int got = await read.ReadAsync(buffer.AsMemory(0, slice), stop).ConfigureAwait(false);
            if (got == 0)
            {
                return;
            }

            await stream.WriteAsync(buffer.AsMemory(0, got), stop).ConfigureAwait(false);
            if (speed > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(got / (double)speed), stop).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A request's lines, up to the blank one after its headers; none where it ended first.</summary>
    internal static async Task<string[]> Head(Stream stream, CancellationToken stop)
    {
        var read = new StringBuilder();
        byte[] one = new byte[1];
        while (read.Length < 16384 && await stream.ReadAsync(one, stop).ConfigureAwait(false) == 1)
        {
            read.Append((char)one[0]);
            if (read.Length >= 4 && read[^1] == '\n' && read.ToString(read.Length - 4, 4) == "\r\n\r\n")
            {
                return read.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            }
        }

        return [];
    }

    private static Task Send(Stream stream, string status, IEnumerable<(string Name, string Value)> headers, CancellationToken stop)
    {
        var text = new StringBuilder($"HTTP/1.1 {status}\r\n");
        foreach ((string name, string value) in headers)
        {
            text.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        if (!status.StartsWith("200", StringComparison.Ordinal) && !status.StartsWith("206", StringComparison.Ordinal))
        {
            text.Append("Content-Length: 0\r\n");
        }

        text.Append("Connection: close\r\n\r\n");
        return stream.WriteAsync(Encoding.ASCII.GetBytes(text.ToString()), stop).AsTask();
    }
}
