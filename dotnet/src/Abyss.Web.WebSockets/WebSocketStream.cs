namespace System.Net.WebSockets;

/// <summary>
/// A WebSocket as a stream: its messages read one after another, and each write sent as a message
/// of its own; or one message alone, read to its end or written in pieces until the stream is
/// disposed. Only asynchronously, as a browser's one thread cannot wait for the other end.
/// </summary>
public class WebSocketStream : Stream
{
    private readonly WebSocket _webSocket;
    private readonly Kind _kind;
    private readonly WebSocketMessageType _writeMessageType;
    private readonly bool _ownsWebSocket;
    private readonly TimeSpan _closeTimeout;
    private bool _ended;
    private bool _disposed;

    private protected WebSocketStream(WebSocket webSocket, Kind kind, WebSocketMessageType writeMessageType, bool ownsWebSocket, TimeSpan closeTimeout)
    {
        ArgumentNullException.ThrowIfNull(webSocket);
        if (writeMessageType is not (WebSocketMessageType.Text or WebSocketMessageType.Binary))
        {
            throw new ArgumentOutOfRangeException(nameof(writeMessageType));
        }

        _webSocket = webSocket;
        _kind = kind;
        _writeMessageType = writeMessageType;
        _ownsWebSocket = ownsWebSocket;
        _closeTimeout = closeTimeout;
    }

    private protected enum Kind
    {
        Both,
        ReadOneMessage,
        WriteOneMessage,
    }

    /// <summary>The WebSocket read and written.</summary>
    public WebSocket WebSocket => _webSocket;

    /// <inheritdoc/>
    public override bool CanRead => !_disposed && _kind != Kind.WriteOneMessage;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => !_disposed && _kind != Kind.ReadOneMessage;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>A stream of the WebSocket's messages, each write sent as one of the type given; the WebSocket closed with it where it owns it.</summary>
    public static WebSocketStream Create(WebSocket webSocket, WebSocketMessageType writeMessageType, bool ownsWebSocket = false) =>
        new(webSocket, Kind.Both, writeMessageType, ownsWebSocket, Timeout.InfiniteTimeSpan);

    /// <summary>A stream of the WebSocket's messages, which owns it, closing it within the time given as it is disposed.</summary>
    public static WebSocketStream Create(WebSocket webSocket, WebSocketMessageType writeMessageType, TimeSpan closeTimeout) =>
        new(webSocket, Kind.Both, writeMessageType, ownsWebSocket: true, closeTimeout);

    /// <summary>A stream that writes one message in pieces, its end sent as the stream is disposed.</summary>
    public static WebSocketStream CreateWritableMessageStream(WebSocket webSocket, WebSocketMessageType writeMessageType) =>
        new(webSocket, Kind.WriteOneMessage, writeMessageType, ownsWebSocket: false, Timeout.InfiniteTimeSpan);

    /// <summary>A stream that reads the next message to its end.</summary>
    public static WebSocketStream CreateReadableMessageStream(WebSocket webSocket) =>
        new(webSocket, Kind.ReadOneMessage, WebSocketMessageType.Binary, ownsWebSocket: false, Timeout.InfiniteTimeSpan);

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanRead)
        {
            throw new NotSupportedException();
        }

        if (_ended || buffer.IsEmpty)
        {
            return 0;
        }

        for (; ; )
        {
            ValueWebSocketReceiveResult got = await _webSocket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close)
            {
                _ended = true;
                return 0;
            }

            if (got.EndOfMessage && _kind == Kind.ReadOneMessage)
            {
                _ended = true;
            }

            // A message of no bytes, which a stream cannot give as anything but its end.
            if (got.Count > 0 || _ended)
            {
                return got.Count;
            }
        }
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanWrite)
        {
            throw new NotSupportedException();
        }

        return _webSocket.SendAsync(buffer, _writeMessageType, _kind == Kind.Both, cancellationToken);
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <inheritdoc/>
    public override IAsyncResult BeginRead(byte[] buffer, int offset, int count, AsyncCallback? callback, object? state) =>
        TaskToAsyncResult.Begin(ReadAsync(buffer, offset, count, CancellationToken.None), callback, state);

    /// <inheritdoc/>
    public override int EndRead(IAsyncResult asyncResult) => TaskToAsyncResult.End<int>(asyncResult);

    /// <inheritdoc/>
    public override IAsyncResult BeginWrite(byte[] buffer, int offset, int count, AsyncCallback? callback, object? state) =>
        TaskToAsyncResult.Begin(WriteAsync(buffer, offset, count, CancellationToken.None), callback, state);

    /// <inheritdoc/>
    public override void EndWrite(IAsyncResult asyncResult) => TaskToAsyncResult.End(asyncResult);

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw Waits();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw Waits();

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_kind == Kind.WriteOneMessage && _webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            await _webSocket.SendAsync(ReadOnlyMemory<byte>.Empty, _writeMessageType, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);
        }

        if (_ownsWebSocket)
        {
            if (_webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived or WebSocketState.CloseSent)
            {
                using var soon = new CancellationTokenSource(_closeTimeout);
                try
                {
                    await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, soon.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Not closed in time: the canceled close aborted it.
                }
            }

            _webSocket.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing || _disposed)
        {
            return;
        }

        // Nothing here may wait: a message's end is sent as a ClientWebSocket sends at once, and a
        // WebSocket owned is let go of without the other end's close.
        _disposed = true;
        if (_kind == Kind.WriteOneMessage && _webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            _ = _webSocket.SendAsync(ReadOnlyMemory<byte>.Empty, _writeMessageType, endOfMessage: true, CancellationToken.None);
        }

        if (_ownsWebSocket)
        {
            _webSocket.Dispose();
        }
    }

    private static PlatformNotSupportedException Waits() =>
        new("A WebSocketStream is read and written asynchronously alone in a browser, whose one thread cannot wait for the other end.");
}
