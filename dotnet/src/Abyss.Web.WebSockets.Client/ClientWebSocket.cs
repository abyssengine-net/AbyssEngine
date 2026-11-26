using System.Net.Http;

namespace System.Net.WebSockets;

/// <summary>A client's WebSocket: in a web build, the browser's own, opened through the page.</summary>
public sealed class ClientWebSocket : WebSocket
{
    private Stage _stage;
    private PageWebSocket? _inner;

    /// <summary>A WebSocket not yet connected.</summary>
    public ClientWebSocket() => Options = new ClientWebSocketOptions();

    private enum Stage
    {
        Created,
        Connecting,
        Connected,
        Disposed,
    }

    /// <summary>What the WebSocket is opened with; read-only once it connects.</summary>
    public ClientWebSocketOptions Options { get; }

    /// <inheritdoc/>
    public override WebSocketCloseStatus? CloseStatus => _inner?.CloseStatus;

    /// <inheritdoc/>
    public override string? CloseStatusDescription => _inner?.CloseStatusDescription;

    /// <inheritdoc/>
    public override string? SubProtocol => _inner?.SubProtocol;

    /// <inheritdoc/>
    public override WebSocketState State => _inner?.State ?? _stage switch
    {
        Stage.Created => WebSocketState.None,
        Stage.Connecting => WebSocketState.Connecting,
        _ => WebSocketState.Closed,
    };

    /// <summary>The upgrade's status where <see cref="ClientWebSocketOptions.CollectHttpResponseDetails"/> is set: 101 once open, as a browser tells a page no more.</summary>
    public HttpStatusCode HttpStatusCode { get; private set; }

    /// <summary>The upgrade's response headers: none, as a browser shows a page none of them.</summary>
    public IReadOnlyDictionary<string, IEnumerable<string>>? HttpResponseHeaders { get; set; }

    private PageWebSocket Connected
    {
        get
        {
            ObjectDisposedException.ThrowIf(_stage == Stage.Disposed, this);
            if (_stage != Stage.Connected)
            {
                throw new InvalidOperationException("The WebSocket is not connected.");
            }

            return _inner!;
        }
    }

    /// <summary>Connects to a WebSocket server.</summary>
    public Task ConnectAsync(Uri uri, CancellationToken cancellationToken) => ConnectAsync(uri, null, cancellationToken);

    /// <summary>Connects to a WebSocket server; the browser opens the connection itself, so <paramref name="invoker"/> goes unused.</summary>
    public Task ConnectAsync(Uri uri, HttpMessageInvoker? invoker, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri)
        {
            throw new ArgumentException("This operation is not supported for a relative URI.", nameof(uri));
        }

        if (uri.Scheme is not ("ws" or "wss"))
        {
            throw new ArgumentException("Only Uris starting with 'ws://' or 'wss://' are supported.", nameof(uri));
        }

        ObjectDisposedException.ThrowIf(_stage == Stage.Disposed, this);
        if (_stage != Stage.Created)
        {
            throw new InvalidOperationException("The WebSocket has already been started.");
        }

        _stage = Stage.Connecting;
        Options.SetToReadOnly();
        return ConnectAsyncCore(uri, invoker, cancellationToken);
    }

    /// <inheritdoc/>
    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
        Connected.SendAsync(buffer, messageType, endOfMessage, cancellationToken);

    /// <inheritdoc/>
    public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
        Connected.SendAsync(buffer, messageType, endOfMessage, cancellationToken);

    /// <inheritdoc/>
    public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, WebSocketMessageFlags messageFlags, CancellationToken cancellationToken) =>
        Connected.SendAsync(buffer, messageType, messageFlags, cancellationToken);

    /// <inheritdoc/>
    public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
        Connected.ReceiveAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public override ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Connected.ReceiveAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        Connected.CloseAsync(closeStatus, statusDescription, cancellationToken);

    /// <inheritdoc/>
    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        Connected.CloseOutputAsync(closeStatus, statusDescription, cancellationToken);

    /// <inheritdoc/>
    public override void Abort()
    {
        if (_stage != Stage.Disposed)
        {
            _inner?.Abort();
            Dispose();
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (_stage != Stage.Disposed)
        {
            _stage = Stage.Disposed;
            _inner?.Dispose();
        }
    }

    private async Task ConnectAsyncCore(Uri uri, HttpMessageInvoker? invoker, CancellationToken cancellationToken)
    {
        _inner = new PageWebSocket(uri, Options.RequestedSubProtocols, Options.LeftOut(invoker));
        try
        {
            await _inner.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            Dispose();
            throw;
        }

        ObjectDisposedException.ThrowIf(_stage != Stage.Connecting, this);
        _stage = Stage.Connected;
        if (Options.CollectHttpResponseDetails)
        {
            HttpStatusCode = HttpStatusCode.SwitchingProtocols;
        }
    }
}
