using System.Collections.Specialized;
using System.Security.Principal;

namespace System.Net.WebSockets;

/// <summary>What a WebSocket over a stream is made with.</summary>
public sealed class WebSocketCreationOptions
{
    private string? _subProtocol;
    private TimeSpan _keepAliveInterval = TimeSpan.Zero;
    private TimeSpan _keepAliveTimeout = Timeout.InfiniteTimeSpan;

    /// <summary>Whether the WebSocket is a server's.</summary>
    public bool IsServer { get; set; }

    /// <summary>The sub-protocol agreed to.</summary>
    public string? SubProtocol
    {
        get => _subProtocol;
        set
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
            }

            _subProtocol = value;
        }
    }

    /// <summary>How often a ping is sent; zero for never.</summary>
    public TimeSpan KeepAliveInterval
    {
        get => _keepAliveInterval;
        set
        {
            ThrowIfTooSmall(value);
            _keepAliveInterval = value;
        }
    }

    /// <summary>How long a ping's answer is waited for.</summary>
    public TimeSpan KeepAliveTimeout
    {
        get => _keepAliveTimeout;
        set
        {
            ThrowIfTooSmall(value);
            _keepAliveTimeout = value;
        }
    }

    /// <summary>The compression agreed to.</summary>
    public WebSocketDeflateOptions? DangerousDeflateOptions { get; set; }

    private static void ThrowIfTooSmall(TimeSpan value)
    {
        if (value != Timeout.InfiniteTimeSpan && value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"The argument must be a value greater than {Timeout.InfiniteTimeSpan}.");
        }
    }
}

/// <summary>The per-message compression of a WebSocket (RFC 7692).</summary>
public sealed class WebSocketDeflateOptions
{
    private int _clientMaxWindowBits = 15;
    private int _serverMaxWindowBits = 15;

    /// <summary>The client's window, as a power of two, 9 to 15.</summary>
    public int ClientMaxWindowBits
    {
        get => _clientMaxWindowBits;
        set => _clientMaxWindowBits = WindowBits(value);
    }

    /// <summary>Whether the client keeps its context from one message to the next.</summary>
    public bool ClientContextTakeover { get; set; } = true;

    /// <summary>The server's window, as a power of two, 9 to 15.</summary>
    public int ServerMaxWindowBits
    {
        get => _serverMaxWindowBits;
        set => _serverMaxWindowBits = WindowBits(value);
    }

    /// <summary>Whether the server keeps its context from one message to the next.</summary>
    public bool ServerContextTakeover { get; set; } = true;

    private static int WindowBits(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 9);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 15);
        return value;
    }
}

/// <summary>A server's WebSocket request, as a listener has it.</summary>
public abstract class WebSocketContext
{
    /// <summary>A context of a kind of its own.</summary>
    protected WebSocketContext()
    {
    }

    /// <summary>The request's cookies.</summary>
    public abstract CookieCollection CookieCollection { get; }

    /// <summary>The request's headers.</summary>
    public abstract NameValueCollection Headers { get; }

    /// <summary>Whether the client is authenticated.</summary>
    public abstract bool IsAuthenticated { get; }

    /// <summary>Whether the client is on this machine.</summary>
    public abstract bool IsLocal { get; }

    /// <summary>Whether the connection is secure.</summary>
    public abstract bool IsSecureConnection { get; }

    /// <summary>The request's origin.</summary>
    public abstract string Origin { get; }

    /// <summary>The request's address.</summary>
    public abstract Uri RequestUri { get; }

    /// <summary>The request's Sec-WebSocket-Key.</summary>
    public abstract string SecWebSocketKey { get; }

    /// <summary>The sub-protocols the request asks for.</summary>
    public abstract IEnumerable<string> SecWebSocketProtocols { get; }

    /// <summary>The request's Sec-WebSocket-Version.</summary>
    public abstract string SecWebSocketVersion { get; }

    /// <summary>The client's identity.</summary>
    public abstract IPrincipal? User { get; }

    /// <summary>The WebSocket accepted.</summary>
    public abstract WebSocket WebSocket { get; }
}
