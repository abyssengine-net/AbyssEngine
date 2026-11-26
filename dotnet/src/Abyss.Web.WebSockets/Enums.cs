namespace System.Net.WebSockets;

/// <summary>Why a WebSocket was closed, as its close frame says it (RFC 6455 7.4.1).</summary>
public enum WebSocketCloseStatus
{
    /// <summary>Closed as it was meant to be.</summary>
    NormalClosure = 1000,

    /// <summary>An end going away, a server going down or a page left.</summary>
    EndpointUnavailable = 1001,

    /// <summary>An error of the protocol.</summary>
    ProtocolError = 1002,

    /// <summary>A kind of message the end cannot take.</summary>
    InvalidMessageType = 1003,

    /// <summary>No code given.</summary>
    Empty = 1005,

    /// <summary>A message whose data did not fit its type, text that is not UTF-8.</summary>
    InvalidPayloadData = 1007,

    /// <summary>A message against the end's policy.</summary>
    PolicyViolation = 1008,

    /// <summary>A message too big to take.</summary>
    MessageTooBig = 1009,

    /// <summary>An extension the client needed and the server did not agree to.</summary>
    MandatoryExtension = 1010,

    /// <summary>The server could not go on.</summary>
    InternalServerError = 1011,
}

/// <summary>What went wrong with a WebSocket.</summary>
public enum WebSocketError
{
    /// <summary>Nothing.</summary>
    Success,

    /// <summary>A kind of message that was not expected.</summary>
    InvalidMessageType,

    /// <summary>The connection failed.</summary>
    Faulted,

    /// <summary>An error of the system's.</summary>
    NativeError,

    /// <summary>A request that is not a WebSocket's.</summary>
    NotAWebSocket,

    /// <summary>A version of the protocol the other end does not speak.</summary>
    UnsupportedVersion,

    /// <summary>A sub-protocol the other end does not speak.</summary>
    UnsupportedProtocol,

    /// <summary>A header that is wrong.</summary>
    HeaderError,

    /// <summary>The other end gone without closing.</summary>
    ConnectionClosedPrematurely,

    /// <summary>A call the WebSocket's state does not allow.</summary>
    InvalidState,
}

/// <summary>How a message is sent.</summary>
[Flags]
public enum WebSocketMessageFlags
{
    /// <summary>A piece of a message, more to come.</summary>
    None = 0,

    /// <summary>The message's last piece.</summary>
    EndOfMessage = 1,

    /// <summary>Not compressed, where compression was agreed to.</summary>
    DisableCompression = 2,
}

/// <summary>The kind of a message.</summary>
public enum WebSocketMessageType
{
    /// <summary>UTF-8 text.</summary>
    Text,

    /// <summary>Bytes.</summary>
    Binary,

    /// <summary>The other end's close.</summary>
    Close,
}

/// <summary>Where a WebSocket is in its life.</summary>
public enum WebSocketState
{
    /// <summary>Not yet connecting.</summary>
    None,

    /// <summary>Connecting.</summary>
    Connecting,

    /// <summary>Open, sending and receiving.</summary>
    Open,

    /// <summary>A close sent, the other end's not yet received.</summary>
    CloseSent,

    /// <summary>The other end's close received, this end's not yet sent.</summary>
    CloseReceived,

    /// <summary>Closed by both ends.</summary>
    Closed,

    /// <summary>Ended without a close.</summary>
    Aborted,
}
