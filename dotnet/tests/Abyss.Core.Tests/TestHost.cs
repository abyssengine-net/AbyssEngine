using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A web host on this computer for a test: files by path, a request for a range answered with the
/// rest of the file, and, as a test asks, a file cut off after some bytes or left hanging after its
/// headers, once.
/// </summary>
internal sealed class TestHost : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly List<string> _asked = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private int _cutAfter = -1;
    private bool _hang;

    public TestHost()
    {
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
        _ = Task.Run(Serve);
    }

    /// <summary>Where it answers: <c>http://127.0.0.1:port/</c>.</summary>
    public Uri Address { get; }

    /// <summary>What it was asked for, each as its path and the range asked for: <c>/win64/bonus.abypack bytes=500-</c>.</summary>
    public IReadOnlyList<string> Asked
    {
        get
        {
            lock (_gate)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>Serves <paramref name="bytes"/> at <paramref name="path"/>, which starts with a slash.</summary>
    public void Put(string path, byte[] bytes)
    {
        lock (_gate)
        {
            _files[path] = bytes;
        }
    }

    /// <summary>Takes away what is served at <paramref name="path"/>.</summary>
    public void Take(string path)
    {
        lock (_gate)
        {
            _files.Remove(path);
        }
    }

    /// <summary>Cuts the next file it serves off after <paramref name="bytes"/> of it, the connection closed.</summary>
    public void CutNextAfter(int bytes)
    {
        lock (_gate)
        {
            _cutAfter = bytes;
        }
    }

    /// <summary>Leaves the next file it serves hanging after its headers, nothing more sent.</summary>
    public void HangNext()
    {
        lock (_gate)
        {
            _hang = true;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception stopped) when (stopped is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => Answer(client));
        }
    }

    private async Task Answer(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                var head = new StringBuilder();
                var one = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(one) == 1)
                {
                    head.Append((char)one[0]);
                }

                string[] lines = head.ToString().Split("\r\n");
                string path = lines[0].Split(' ')[1];
                string? range = lines.FirstOrDefault(line => line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))?.Split(':', 2)[1].Trim();
                byte[]? file;
                int cut;
                bool hang;
                lock (_gate)
                {
                    _asked.Add(range is null ? path : $"{path} {range}");
                    _files.TryGetValue(path, out file);
                    cut = file is null ? -1 : _cutAfter;
                    hang = file is not null && _hang;
                    if (file is not null)
                    {
                        _cutAfter = -1;
                        _hang = false;
                    }
                }

                if (file is null)
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                    return;
                }

                long from = range is { } asked && asked.StartsWith("bytes=", StringComparison.Ordinal) ? long.Parse(asked[6..].TrimEnd('-'), System.Globalization.CultureInfo.InvariantCulture) : 0;
                string status = from > 0 ? "206 Partial Content" : "200 OK";
                string ranged = from > 0 ? $"Content-Range: bytes {from}-{file.Length - 1}/{file.Length}\r\n" : string.Empty;
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {file.Length - from}\r\n{ranged}Connection: close\r\n\r\n"));
                if (hang)
                {
                    await Task.Delay(Timeout.Infinite, _stop.Token);
                }

                int length = (int)(file.Length - from);
                await stream.WriteAsync(file.AsMemory((int)from, cut >= 0 ? Math.Min(cut, length) : length));
            }
            catch (Exception ended) when (ended is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The client went, or the host stopped.
            }
        }
    }
}
