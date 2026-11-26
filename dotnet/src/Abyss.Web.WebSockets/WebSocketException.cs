using System.ComponentModel;
using System.Runtime.Serialization;

namespace System.Net.WebSockets;

/// <summary>What went wrong with a WebSocket.</summary>
public sealed class WebSocketException : Win32Exception
{
    /// <summary>A WebSocket's error of no kind given.</summary>
    public WebSocketException()
        : this(WebSocketError.Success, 0, null, null)
    {
    }

    /// <summary>A WebSocket's error of the system's.</summary>
    public WebSocketException(int nativeError)
        : this(WebSocketError.NativeError, nativeError, null, null)
    {
    }

    /// <summary>A WebSocket's error of the system's, and what it came of.</summary>
    public WebSocketException(int nativeError, Exception? innerException)
        : this(WebSocketError.NativeError, nativeError, null, innerException)
    {
    }

    /// <summary>A WebSocket's error of the system's, said.</summary>
    public WebSocketException(int nativeError, string? message)
        : this(WebSocketError.NativeError, nativeError, message, null)
    {
    }

    /// <summary>A WebSocket's error of a kind.</summary>
    public WebSocketException(WebSocketError error)
        : this(error, 0, null, null)
    {
    }

    /// <summary>A WebSocket's error of a kind, and what it came of.</summary>
    public WebSocketException(WebSocketError error, Exception? innerException)
        : this(error, 0, null, innerException)
    {
    }

    /// <summary>A WebSocket's error of a kind, with the system's.</summary>
    public WebSocketException(WebSocketError error, int nativeError)
        : this(error, nativeError, null, null)
    {
    }

    /// <summary>A WebSocket's error of a kind, with the system's, and what it came of.</summary>
    public WebSocketException(WebSocketError error, int nativeError, Exception? innerException)
        : this(error, nativeError, null, innerException)
    {
    }

    /// <summary>A WebSocket's error of a kind, with the system's, said.</summary>
    public WebSocketException(WebSocketError error, int nativeError, string? message)
        : this(error, nativeError, message, null)
    {
    }

    /// <summary>A WebSocket's error of a kind, with the system's, said, and what it came of.</summary>
    public WebSocketException(WebSocketError error, int nativeError, string? message, Exception? innerException)
        : base(message ?? Said(error), innerException)
    {
        WebSocketErrorCode = error;
        NativeError = nativeError;
        if (nativeError < 0)
        {
            HResult = nativeError;
        }
    }

    /// <summary>A WebSocket's error of a kind, said.</summary>
    public WebSocketException(WebSocketError error, string? message)
        : this(error, 0, message, null)
    {
    }

    /// <summary>A WebSocket's error of a kind, said, and what it came of.</summary>
    public WebSocketException(WebSocketError error, string? message, Exception? innerException)
        : this(error, 0, message, innerException)
    {
    }

    /// <summary>A WebSocket's error, said.</summary>
    public WebSocketException(string? message)
        : this(WebSocketError.Success, 0, message, null)
    {
    }

    /// <summary>A WebSocket's error, said, and what it came of.</summary>
    public WebSocketException(string? message, Exception? innerException)
        : this(WebSocketError.Success, 0, message, innerException)
    {
    }

    /// <summary>The system's error.</summary>
    public override int ErrorCode => NativeError;

    /// <summary>The kind of error.</summary>
    public WebSocketError WebSocketErrorCode { get; }

    private int NativeError { get; }

    /// <inheritdoc/>
    [Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
    public override void GetObjectData(SerializationInfo info, StreamingContext context)
    {
        base.GetObjectData(info, context);
        info.AddValue(nameof(WebSocketErrorCode), WebSocketErrorCode);
        info.AddValue(nameof(NativeError), NativeError);
    }

    private static string Said(WebSocketError error) => error switch
    {
        WebSocketError.InvalidMessageType => "The received message type is invalid.",
        WebSocketError.Faulted => "An exception caused the WebSocket to enter the Aborted state.",
        WebSocketError.NativeError => "An internal WebSocket error occurred.",
        WebSocketError.NotAWebSocket => "A WebSocket operation was called on a request or response that is not a WebSocket.",
        WebSocketError.UnsupportedVersion => "Unsupported WebSocket version.",
        WebSocketError.UnsupportedProtocol => "The WebSocket request or response operation was called with unsupported protocol(s).",
        WebSocketError.HeaderError => "The WebSocket request or response contained unsupported header(s).",
        WebSocketError.ConnectionClosedPrematurely => "The remote party closed the WebSocket connection without completing the close handshake.",
        WebSocketError.InvalidState => "The WebSocket instance cannot be used for communication because it has been transitioned into an invalid state.",
        _ => "An internal WebSocket error occurred.",
    };
}
