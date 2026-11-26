using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace System.Net.WebSockets;

/// <summary>
/// A WebSocket: messages sent and received, and its close. In a web build a ClientWebSocket, which
/// the browser's own WebSocket answers; one made over a stream of its own cannot be, as a page has no
/// stream to a server.
/// </summary>
public abstract class WebSocket : IDisposable
{
    /// <summary>A WebSocket of a kind of its own.</summary>
    protected WebSocket()
    {
    }

    /// <summary>How often a ping is sent where nothing else says.</summary>
    public static TimeSpan DefaultKeepAliveInterval => TimeSpan.FromSeconds(30);

    /// <summary>Why the WebSocket was closed, once it was.</summary>
    public abstract WebSocketCloseStatus? CloseStatus { get; }

    /// <summary>What the close said of why.</summary>
    public abstract string? CloseStatusDescription { get; }

    /// <summary>Where the WebSocket is in its life.</summary>
    public abstract WebSocketState State { get; }

    /// <summary>The sub-protocol agreed to.</summary>
    public abstract string? SubProtocol { get; }

    /// <summary>A buffer for a client's WebSocket of a kind of its own.</summary>
    public static ArraySegment<byte> CreateClientBuffer(int receiveBufferSize, int sendBufferSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(receiveBufferSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sendBufferSize);
        return new ArraySegment<byte>(new byte[Math.Max(receiveBufferSize, sendBufferSize)]);
    }

    /// <summary>A buffer for a server's WebSocket of a kind of its own.</summary>
    public static ArraySegment<byte> CreateServerBuffer(int receiveBufferSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(receiveBufferSize);
        return new ArraySegment<byte>(new byte[receiveBufferSize]);
    }

    /// <summary>A client's WebSocket over a stream; not in a web build, which has no stream to a server.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static WebSocket CreateClientWebSocket(Stream innerStream, string? subProtocol, int receiveBufferSize, int sendBufferSize, TimeSpan keepAliveInterval, bool useZeroMaskingKey, ArraySegment<byte> internalBuffer) =>
        throw OverAStream();

    /// <summary>A WebSocket over a stream; not in a web build, which has no stream to a server.</summary>
    public static WebSocket CreateFromStream(Stream stream, bool isServer, string? subProtocol, TimeSpan keepAliveInterval) =>
        throw OverAStream();

    /// <summary>A WebSocket over a stream; not in a web build, which has no stream to a server.</summary>
    public static WebSocket CreateFromStream(Stream stream, WebSocketCreationOptions options) =>
        throw OverAStream();

    /// <summary>Always true.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsApplicationTargeting45() => true;

    /// <summary>The WebSocket schemes registered for WebRequest; not in a web build.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void RegisterPrefixes() => throw new PlatformNotSupportedException();

    /// <summary>Ends the WebSocket at once, without a close.</summary>
    public abstract void Abort();

    /// <summary>Closes the WebSocket: sends a close, and waits for the other end's.</summary>
    public abstract Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken);

    /// <summary>Sends a close without waiting for the other end's.</summary>
    public abstract Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken);

    /// <summary>Lets go of the WebSocket.</summary>
    public abstract void Dispose();

    /// <summary>Receives what comes next, as much of it as the buffer takes.</summary>
    public abstract Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken);

    /// <summary>Receives what comes next, as much of it as the buffer takes.</summary>
    public virtual async ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (MemoryMarshal.TryGetArray(buffer, out ArraySegment<byte> array))
        {
            WebSocketReceiveResult got = await ReceiveAsync(array, cancellationToken).ConfigureAwait(false);
            return new ValueWebSocketReceiveResult(got.Count, got.MessageType, got.EndOfMessage);
        }

        byte[] rented = ArrayPool<byte>.Shared.Rent(buffer.Length);
        try
        {
            WebSocketReceiveResult got = await ReceiveAsync(new ArraySegment<byte>(rented, 0, buffer.Length), cancellationToken).ConfigureAwait(false);
            rented.AsSpan(0, got.Count).CopyTo(buffer.Span);
            return new ValueWebSocketReceiveResult(got.Count, got.MessageType, got.EndOfMessage);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Sends a message, or a piece of one.</summary>
    public abstract Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken);

    /// <summary>Sends a message, or a piece of one.</summary>
    public virtual ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        if (MemoryMarshal.TryGetArray(buffer, out ArraySegment<byte> array))
        {
            return new ValueTask(SendAsync(array, messageType, endOfMessage, cancellationToken));
        }

        return SendRentedAsync(buffer, messageType, endOfMessage, cancellationToken);
    }

    /// <summary>Sends a message, or a piece of one, as the flags say.</summary>
    public virtual ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, WebSocketMessageFlags messageFlags, CancellationToken cancellationToken) =>
        SendAsync(buffer, messageType, (messageFlags & WebSocketMessageFlags.EndOfMessage) != 0, cancellationToken);

    /// <summary>Whether a state is one a WebSocket never leaves.</summary>
    protected static bool IsStateTerminal(WebSocketState state) => state is WebSocketState.Closed or WebSocketState.Aborted;

    /// <summary>Throws unless the state is among those given.</summary>
    protected static void ThrowOnInvalidState(WebSocketState state, params WebSocketState[] validStates)
    {
        if (Array.IndexOf(validStates, state) < 0)
        {
            throw new WebSocketException(
                WebSocketError.InvalidState,
                $"The WebSocket is in an invalid state ('{state}') for this operation. Valid states are: '{string.Join(", ", validStates)}'");
        }
    }

    private static PlatformNotSupportedException OverAStream() =>
        new("A WebSocket over a stream cannot be made in a browser, which has no stream to a server; a ClientWebSocket opens the browser's own.");

    private async ValueTask SendRentedAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        byte[] rented = ArrayPool<byte>.Shared.Rent(buffer.Length);
        try
        {
            buffer.Span.CopyTo(rented);
            await SendAsync(new ArraySegment<byte>(rented, 0, buffer.Length), messageType, endOfMessage, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
