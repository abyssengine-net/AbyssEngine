namespace System.Net.WebSockets;

/// <summary>What a receive took: how much, of what kind of message, whether its end, and a close's status.</summary>
public class WebSocketReceiveResult
{
    /// <summary>What a receive of a message's data took.</summary>
    public WebSocketReceiveResult(int count, WebSocketMessageType messageType, bool endOfMessage)
        : this(count, messageType, endOfMessage, null, null)
    {
    }

    /// <summary>What a receive took, a close's status and its description among it.</summary>
    public WebSocketReceiveResult(int count, WebSocketMessageType messageType, bool endOfMessage, WebSocketCloseStatus? closeStatus, string? closeStatusDescription)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Count = count;
        MessageType = messageType;
        EndOfMessage = endOfMessage;
        CloseStatus = closeStatus;
        CloseStatusDescription = closeStatusDescription;
    }

    /// <summary>How many bytes were received.</summary>
    public int Count { get; }

    /// <summary>Whether the message ends with them.</summary>
    public bool EndOfMessage { get; }

    /// <summary>The kind of message they are of.</summary>
    public WebSocketMessageType MessageType { get; }

    /// <summary>The other end's close status, for a close.</summary>
    public WebSocketCloseStatus? CloseStatus { get; }

    /// <summary>The other end's close description, for a close.</summary>
    public string? CloseStatusDescription { get; }
}

/// <summary>What a receive took, as a value: how much, of what kind of message, and whether its end.</summary>
public readonly struct ValueWebSocketReceiveResult
{
    /// <summary>What a receive took.</summary>
    public ValueWebSocketReceiveResult(int count, WebSocketMessageType messageType, bool endOfMessage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if ((uint)messageType > (uint)WebSocketMessageType.Close)
        {
            throw new ArgumentOutOfRangeException(nameof(messageType));
        }

        Count = count;
        MessageType = messageType;
        EndOfMessage = endOfMessage;
    }

    /// <summary>How many bytes were received.</summary>
    public int Count { get; }

    /// <summary>Whether the message ends with them.</summary>
    public bool EndOfMessage { get; }

    /// <summary>The kind of message they are of.</summary>
    public WebSocketMessageType MessageType { get; }
}
