using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace System.Net.WebSockets;

/// <summary>
/// What a <see cref="ClientWebSocket"/> is opened with. A browser's WebSocket takes its address and
/// sub-protocols alone: what else is set is kept, as a library that sets it expects, and what would
/// have been sent warned of in the console as the socket opens.
/// </summary>
public sealed class ClientWebSocketOptions
{
    private bool _isReadOnly;
    private Version _version = System.Net.HttpVersion.Version11;
    private HttpVersionPolicy _versionPolicy;
    private bool _useDefaultCredentials;
    private ICredentials? _credentials;
    private IWebProxy? _proxy;
    private X509CertificateCollection? _clientCertificates;
    private RemoteCertificateValidationCallback? _remoteCertificateValidationCallback;
    private CookieContainer? _cookies;
    private TimeSpan _keepAliveInterval = TimeSpan.FromSeconds(30);
    private TimeSpan _keepAliveTimeout = Timeout.InfiniteTimeSpan;
    private bool _collectHttpResponseDetails;
    private WebHeaderCollection? _requestHeaders;

    internal ClientWebSocketOptions()
    {
    }

    /// <summary>The HTTP version the upgrade asks for; the browser picks its own.</summary>
    public Version HttpVersion
    {
        get => _version;
        set
        {
            ThrowIfReadOnly();
            ArgumentNullException.ThrowIfNull(value);
            _version = value;
        }
    }

    /// <summary>How the HTTP version asked for is held to; the browser picks its own.</summary>
    public HttpVersionPolicy HttpVersionPolicy
    {
        get => _versionPolicy;
        set
        {
            ThrowIfReadOnly();
            _versionPolicy = value;
        }
    }

    /// <summary>Whether the user's default credentials are sent; a browser's WebSocket sends none.</summary>
    public bool UseDefaultCredentials
    {
        get => _useDefaultCredentials;
        set
        {
            ThrowIfReadOnly();
            _useDefaultCredentials = value;
        }
    }

    /// <summary>The credentials sent; a browser's WebSocket sends none.</summary>
    public ICredentials? Credentials
    {
        get => _credentials;
        set
        {
            ThrowIfReadOnly();
            _credentials = value;
        }
    }

    /// <summary>The proxy connected through; the browser uses its own.</summary>
    public IWebProxy? Proxy
    {
        get => _proxy;
        set
        {
            ThrowIfReadOnly();
            _proxy = value;
        }
    }

    /// <summary>The client certificates offered; a browser's WebSocket offers none.</summary>
    public X509CertificateCollection ClientCertificates
    {
        get => _clientCertificates ??= [];
        set
        {
            ThrowIfReadOnly();
            ArgumentNullException.ThrowIfNull(value);
            _clientCertificates = value;
        }
    }

    /// <summary>The check of the server's certificate; the browser checks it itself.</summary>
    public RemoteCertificateValidationCallback? RemoteCertificateValidationCallback
    {
        get => _remoteCertificateValidationCallback;
        set
        {
            ThrowIfReadOnly();
            _remoteCertificateValidationCallback = value;
        }
    }

    /// <summary>The cookies sent; the browser sends the site's own.</summary>
    public CookieContainer? Cookies
    {
        get => _cookies;
        set
        {
            ThrowIfReadOnly();
            _cookies = value;
        }
    }

    /// <summary>How often a ping is sent; the browser keeps the connection alive itself.</summary>
    public TimeSpan KeepAliveInterval
    {
        get => _keepAliveInterval;
        set
        {
            ThrowIfReadOnly();
            ThrowIfTooSmall(value);
            _keepAliveInterval = value;
        }
    }

    /// <summary>How long a ping's answer is waited for; the browser keeps the connection alive itself.</summary>
    public TimeSpan KeepAliveTimeout
    {
        get => _keepAliveTimeout;
        set
        {
            ThrowIfReadOnly();
            ThrowIfTooSmall(value);
            _keepAliveTimeout = value;
        }
    }

    /// <summary>The compression asked for; the browser asks for its own.</summary>
    public WebSocketDeflateOptions? DangerousDeflateOptions { get; set; }

    /// <summary>Whether <see cref="ClientWebSocket.HttpStatusCode"/> is kept.</summary>
    public bool CollectHttpResponseDetails
    {
        get => _collectHttpResponseDetails;
        set
        {
            ThrowIfReadOnly();
            _collectHttpResponseDetails = value;
        }
    }

    /// <summary>The sub-protocols asked for, in order.</summary>
    internal List<string> RequestedSubProtocols { get; } = [];

    /// <summary>A header for the upgrade request; a browser's WebSocket sends none of a page's own.</summary>
    public void SetRequestHeader(string headerName, string? headerValue)
    {
        ThrowIfReadOnly();
        (_requestHeaders ??= []).Set(headerName, headerValue);
    }

    /// <summary>Asks for a sub-protocol.</summary>
    public void AddSubProtocol(string subProtocol)
    {
        ThrowIfReadOnly();
        ArgumentException.ThrowIfNullOrWhiteSpace(subProtocol);
        foreach (char c in subProtocol)
        {
            // A token of HTTP's (RFC 7230 3.2.6), which the browser refuses otherwise.
            if (c is < '!' or > '~' or '(' or ')' or '<' or '>' or '@' or ',' or ';' or ':' or '\\' or '"' or '/' or '[' or ']' or '?' or '=' or '{' or '}')
            {
                throw new ArgumentException($"The WebSocket protocol '{subProtocol}' is invalid because it contains the invalid character '{c}'.", nameof(subProtocol));
            }
        }

        if (RequestedSubProtocols.Exists(asked => string.Equals(asked, subProtocol, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"Duplicate protocols are not allowed: '{subProtocol}'.", nameof(subProtocol));
        }

        RequestedSubProtocols.Add(subProtocol);
    }

    /// <summary>The sizes of the buffers; the browser keeps its own.</summary>
    public void SetBuffer(int receiveBufferSize, int sendBufferSize)
    {
        ThrowIfReadOnly();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(receiveBufferSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sendBufferSize);
    }

    /// <summary>The sizes of the buffers, and one to use; the browser keeps its own.</summary>
    public void SetBuffer(int receiveBufferSize, int sendBufferSize, ArraySegment<byte> buffer)
    {
        ThrowIfReadOnly();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(receiveBufferSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sendBufferSize);
        ArgumentNullException.ThrowIfNull(buffer.Array, nameof(buffer));
        ArgumentOutOfRangeException.ThrowIfZero(buffer.Count, nameof(buffer));
    }

    internal void SetToReadOnly() => _isReadOnly = true;

    /// <summary>What was set that a browser's WebSocket cannot be given, said for the console; empty for nothing.</summary>
    internal string LeftOut(HttpMessageInvoker? invoker)
    {
        List<string> left = [];
        if (_requestHeaders is { Count: > 0 })
        {
            left.Add($"the headers {string.Join(", ", _requestHeaders.AllKeys)}");
        }

        if (_cookies is { Count: > 0 })
        {
            left.Add("the cookies");
        }

        if (_useDefaultCredentials || _credentials is not null)
        {
            left.Add("the credentials");
        }

        if (_clientCertificates is { Count: > 0 })
        {
            left.Add("the client certificates");
        }

        if (_remoteCertificateValidationCallback is not null)
        {
            left.Add("the certificate check");
        }

        if (invoker is not null)
        {
            left.Add("the HttpMessageInvoker");
        }

        return string.Join("; ", left);
    }

    private static void ThrowIfTooSmall(TimeSpan value)
    {
        if (value != Timeout.InfiniteTimeSpan && value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"The argument must be a value greater than {Timeout.InfiniteTimeSpan}.");
        }
    }

    private void ThrowIfReadOnly()
    {
        if (_isReadOnly)
        {
            throw new InvalidOperationException("The WebSocket has already been started.");
        }
    }
}
