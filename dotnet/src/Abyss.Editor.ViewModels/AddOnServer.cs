using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The editor's add-on server: a folder - the game's <c>builds</c> - served on this computer alone,
/// at <c>http://127.0.0.1:8790/</c>, as a host serves a game's add-ons and its web build, so they are
/// tried before anything is uploaded: Build And Run points the game it starts at it.
/// </summary>
/// <remarks>
/// <para>
/// As a host does: a request for a range is answered with the rest of the file, which a download
/// cut off goes on with; a browser keeps each file and asks on each visit whether it changed,
/// answered 304 where it has not; and a list of add-ons is never kept, so a new one is seen at once.
/// A folder asked for is its <c>index.html</c>, a web build's page.
/// </para>
/// <para>
/// <b>Slowed down</b> to <see cref="Speed"/> bytes a second, as a weak connection is, so a download's
/// bar can be watched. Each request is said in the log.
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

    /// <summary>Where it answers, <c>http://127.0.0.1:8790/</c>; null while it does not.</summary>
    public Uri? Address { get; private set; }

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

    /// <summary>Serves <paramref name="root"/> from now on, answering on <see cref="PreferredPort"/>, or the next free port, where it does not already.</summary>
    /// <exception cref="SocketException">No port near it is free.</exception>
    public void Start(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);

        Root = root;
        if (_listener is not null)
        {
            return;
        }

        TcpListener? listener = null;
        for (int port = PreferredPort; port < PreferredPort + 20 && listener is null; port++)
        {
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
            }
            catch (SocketException)
            {
                listener = null;
            }
        }

        if (listener is null)
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
        }

        _listener = listener;
        _stop = new CancellationTokenSource();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        Log.Write(LogSeverity.Info, Source, $"serving {Root} at {Address}");
        CancellationToken stop = _stop.Token;
        _ = Task.Run(() => Serve(listener, stop));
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
    private static async Task<string[]> Head(Stream stream, CancellationToken stop)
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
