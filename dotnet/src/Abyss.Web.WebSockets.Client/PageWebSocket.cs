using System.Text;

namespace System.Net.WebSockets;

/// <summary>
/// A WebSocket the browser holds, as a <see cref="WebSocket"/>: its states, its close handshake and
/// its errors as .NET's own socket has them (ManagedWebSocket), where the browser lets them be.
/// </summary>
/// <remarks>
/// The browser takes a whole message at a time, so the pieces of one sent without its end are kept
/// until it comes; it hands over a whole message too, which is received in as many pieces as the
/// buffers given take. It answers a close itself, so the socket is closed once the other end's close
/// is received, though .NET's states say CloseReceived until the game closes too. A canceled receive
/// or close aborts the socket, as .NET's does.
/// </remarks>
internal sealed class PageWebSocket : WebSocket
{
    private readonly int _socket;
    private WebSocketState _state = WebSocketState.Connecting;
    private WebSocketCloseStatus? _closeStatus;
    private string? _closeStatusDescription;
    private string? _subProtocol;
    private bool _disposed;
    private bool _receiving;
    private byte[] _sending = [];
    private int _sendingLength;
    private WebSocketMessageType _sendingType;

    /// <summary>A socket the browser starts opening to <paramref name="uri"/>; <paramref name="leftOut"/>, what it cannot be given, warned of in the console.</summary>
    internal PageWebSocket(Uri uri, IEnumerable<string> protocols, string leftOut) => _socket = Page.Open(uri.AbsoluteUri, protocols, leftOut);

    public override WebSocketCloseStatus? CloseStatus => _closeStatus;

    public override string? CloseStatusDescription => _closeStatusDescription;

    public override WebSocketState State => _state;

    public override string? SubProtocol => _subProtocol;

    /// <summary>Until the socket is open, or why it never will be.</summary>
    internal async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Page.Until(Page.Opened(_socket), cancellationToken).ConfigureAwait(false);
            if (Page.State(_socket) != Page.Opening.Open)
            {
                throw new WebSocketException(WebSocketError.Faulted, "Unable to connect to the remote server");
            }
        }
        catch
        {
            Dispose();
            throw;
        }

        _subProtocol = Page.Protocol(_socket);
        _state = WebSocketState.Open;
    }

    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
        SendAsync(buffer.AsMemory(), messageType, endOfMessage ? WebSocketMessageFlags.EndOfMessage : WebSocketMessageFlags.None, cancellationToken).AsTask();

    public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
        SendAsync(buffer, messageType, endOfMessage ? WebSocketMessageFlags.EndOfMessage : WebSocketMessageFlags.None, cancellationToken);

    public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, WebSocketMessageFlags messageFlags, CancellationToken cancellationToken)
    {
        if (messageType is not (WebSocketMessageType.Text or WebSocketMessageType.Binary))
        {
            throw new ArgumentException(
                $"The message type '{messageType}' is not allowed for the 'SendAsync' operation. Valid message types are: 'Binary, Text'. To close the WebSocket, use the 'CloseOutputAsync' operation instead.",
                nameof(messageType));
        }

        ThrowUnless(WebSocketState.Open, WebSocketState.CloseReceived);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        bool end = (messageFlags & WebSocketMessageFlags.EndOfMessage) != 0;
        ReadOnlySpan<byte> message = buffer.Span;
        if (_sendingLength > 0 || !end)
        {
            if (_sendingLength == 0)
            {
                _sendingType = messageType;
            }

            if (_sending.Length < _sendingLength + message.Length)
            {
                Array.Resize(ref _sending, Math.Max(_sendingLength + message.Length, _sending.Length * 2));
            }

            message.CopyTo(_sending.AsSpan(_sendingLength));
            _sendingLength += message.Length;
            if (!end)
            {
                return ValueTask.CompletedTask;
            }

            message = _sending.AsSpan(0, _sendingLength);
            messageType = _sendingType;
        }

        bool sent = Page.Send(_socket, message, messageType == WebSocketMessageType.Binary);
        _sendingLength = 0;
        return sent ? ValueTask.CompletedTask : ValueTask.FromException(new WebSocketException(WebSocketError.InvalidState, "The WebSocket is closed."));
    }

    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        ValueWebSocketReceiveResult got = await ReceiveAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
        return got.MessageType == WebSocketMessageType.Close
            ? new WebSocketReceiveResult(got.Count, got.MessageType, got.EndOfMessage, _closeStatus, _closeStatusDescription)
            : new WebSocketReceiveResult(got.Count, got.MessageType, got.EndOfMessage);
    }

    public override async ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ThrowUnless(WebSocketState.Open, WebSocketState.CloseSent);
        if (_receiving)
        {
            throw new InvalidOperationException("There is already one outstanding 'ReceiveAsync' call for this WebSocket instance. ReceiveAsync and SendAsync can be called simultaneously, but at most one outstanding operation for each of them is allowed at the same time.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        _receiving = true;
        try
        {
            for (; ; )
            {
                Page.Received got = Page.Receive(_socket, buffer.Span, out int length, out bool end);
                switch (got)
                {
                    case Page.Received.Text:
                        return new ValueWebSocketReceiveResult(length, WebSocketMessageType.Text, end);
                    case Page.Received.Binary:
                        return new ValueWebSocketReceiveResult(length, WebSocketMessageType.Binary, end);
                    case Page.Received.Closed:
                        _closeStatus = (WebSocketCloseStatus)length;
                        _closeStatusDescription = Page.CloseReason(_socket);
                        _state = _state == WebSocketState.CloseSent ? WebSocketState.Closed : WebSocketState.CloseReceived;
                        return new ValueWebSocketReceiveResult(0, WebSocketMessageType.Close, true);
                    case Page.Received.Dropped:
                        ThrowIfGone();
                        _state = WebSocketState.Aborted;
                        throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "The remote party closed the WebSocket connection without completing the close handshake.");
                }

                await WaitAsync(Page.Arrived(_socket), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _receiving = false;
        }
    }

    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        CloseAsync(closeStatus, statusDescription, waitForTheOtherEnd: true, cancellationToken);

    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
        CloseAsync(closeStatus, statusDescription, waitForTheOtherEnd: false, cancellationToken);

    public override void Abort()
    {
        if (_state is not (WebSocketState.Closed or WebSocketState.Aborted))
        {
            _state = WebSocketState.Aborted;
        }

        Dispose();
    }

    public override void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_state < WebSocketState.Aborted)
        {
            _state = WebSocketState.Closed;
        }

        Page.Drop(_socket);
    }

    private async Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, bool waitForTheOtherEnd, CancellationToken cancellationToken)
    {
        ThrowIfInvalid(closeStatus, statusDescription);
        ThrowUnless(WebSocketState.Open, WebSocketState.CloseReceived, WebSocketState.CloseSent, WebSocketState.Closed);
        cancellationToken.ThrowIfCancellationRequested();
        if (_state is WebSocketState.Closed)
        {
            return;
        }

        if (_state is WebSocketState.CloseReceived)
        {
            // The browser answered the other end's close as it came.
            _state = WebSocketState.Closed;
            return;
        }

        if (_state is WebSocketState.Open)
        {
            Page.Close(_socket, closeStatus == WebSocketCloseStatus.Empty ? 0 : (int)closeStatus, statusDescription);
            _state = WebSocketState.CloseSent;
        }

        if (!waitForTheOtherEnd)
        {
            return;
        }

        await WaitAsync(Page.Closed(_socket), cancellationToken).ConfigureAwait(false);
        if (Page.State(_socket) == Page.Opening.Dropped)
        {
            ThrowIfGone();
            _state = WebSocketState.Aborted;
            throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "The remote party closed the WebSocket connection without completing the close handshake.");
        }

        _closeStatus = (WebSocketCloseStatus)Page.CloseCode(_socket);
        _closeStatusDescription = Page.CloseReason(_socket);
        _state = WebSocketState.Closed;
    }

    /// <summary>Until a pollable of the page's is ready; a cancel aborts the socket, as .NET's does.</summary>
    private async Task WaitAsync(int pollable, CancellationToken cancellationToken)
    {
        try
        {
            await Page.Until(pollable, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Abort();
            throw;
        }

        ThrowIfGone();
    }

    /// <summary>Aborted or disposed while a call waited.</summary>
    private void ThrowIfGone()
    {
        if (_state == WebSocketState.Aborted || _disposed)
        {
            throw new WebSocketException(WebSocketError.InvalidState, $"The WebSocket is in an invalid state ('{_state}') for this operation. Valid states are: 'Open, CloseSent'");
        }
    }

    private void ThrowUnless(params ReadOnlySpan<WebSocketState> valid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (WebSocketState state in valid)
        {
            if (state == _state)
            {
                return;
            }
        }

        throw new WebSocketException(WebSocketError.InvalidState, $"The WebSocket is in an invalid state ('{_state}') for this operation. Valid states are: '{string.Join(", ", valid.ToArray())}'");
    }

    private static void ThrowIfInvalid(WebSocketCloseStatus closeStatus, string? statusDescription)
    {
        if (closeStatus == WebSocketCloseStatus.Empty)
        {
            if (!string.IsNullOrEmpty(statusDescription))
            {
                throw new ArgumentException($"The close status description '{statusDescription}' is invalid. When using close status code '{WebSocketCloseStatus.Empty}' the description must be null.", nameof(statusDescription));
            }

            return;
        }

        if ((int)closeStatus is < 1000 or 1006 or 1015)
        {
            throw new ArgumentException($"The close status code '{(int)closeStatus}' is reserved for system use only and cannot be specified when calling this method.", nameof(closeStatus));
        }

        if (statusDescription is not null && Encoding.UTF8.GetByteCount(statusDescription) > 123)
        {
            throw new ArgumentException($"The close status description '{statusDescription}' is too long. The UTF-8 representation of the status description must not be longer than 123 bytes.", nameof(statusDescription));
        }
    }
}
