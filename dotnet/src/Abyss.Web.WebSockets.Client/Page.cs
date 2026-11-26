using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Net.WebSockets;

/// <summary>
/// The browser's WebSockets, as the page answers for them (abyss-web.js, abyssWebWebSocket): each by a
/// handle of the page's, and a wait on one a pollable of WASI's, the kind an HttpClient's response is
/// waited on with, which the engine checks once a frame (Abyss.Core's Browser.Step).
/// </summary>
internal static unsafe class Page
{
    private const string Module = "abyss:web/web-socket";

    private const string EventLoop = "System.Threading.WasiEventLoop, System.Private.CoreLib";

    /// <summary>What <see cref="Receive(int, Span{byte}, out int, out bool)"/> found.</summary>
    internal enum Received
    {
        Nothing = 0,
        Text = 1,
        Binary = 2,

        /// <summary>The other end's close: its code given as the length, its reason by <see cref="CloseReason(int)"/>.</summary>
        Closed = 3,

        /// <summary>Gone without a close: the connection lost, or the socket dropped.</summary>
        Dropped = 4,
    }

    /// <summary>Where a socket the page opens has got to.</summary>
    internal enum Opening
    {
        Connecting = 0,
        Open = 1,
        Closed = 2,
        Dropped = 3,
    }

    /// <summary>A socket to <paramref name="url"/>, asking for <paramref name="protocols"/>; <paramref name="leftOut"/> warned of in the console.</summary>
    internal static int Open(string url, IEnumerable<string> protocols, string leftOut)
    {
        byte[] address = Encoding.UTF8.GetBytes(url);
        byte[] asked = Encoding.UTF8.GetBytes(string.Join(',', protocols));
        byte[] unsent = Encoding.UTF8.GetBytes(leftOut);
        fixed (byte* a = address, p = asked, u = unsent)
        {
            return Open(a, address.Length, p, asked.Length, u, unsent.Length);
        }
    }

    /// <summary>The sub-protocol the server picked, or null for none.</summary>
    internal static string? Protocol(int socket)
    {
        Span<byte> name = stackalloc byte[256];
        int length;
        fixed (byte* at = name)
        {
            length = Protocol(socket, at, name.Length);
        }

        return length == 0 ? null : Encoding.UTF8.GetString(name[..Math.Min(length, name.Length)]);
    }

    /// <summary>A whole message sent; false where the socket is no longer open.</summary>
    internal static bool Send(int socket, ReadOnlySpan<byte> message, bool binary)
    {
        fixed (byte* at = message)
        {
            return Send(socket, at, message.Length, binary ? 1 : 0) == 0;
        }
    }

    /// <summary>As much of the next message as fits, its length and whether it is the end of it; or the close, its code as the length.</summary>
    internal static Received Receive(int socket, Span<byte> into, out int length, out bool end)
    {
        long said;
        Received got;
        fixed (byte* at = into)
        {
            got = (Received)Receive(socket, at, into.Length, &said);
        }

        length = (int)said;
        end = (said >> 32) != 0;
        return got;
    }

    /// <summary>The socket closed, with a code (0 for none) and a reason the browser lets through.</summary>
    internal static void Close(int socket, int code, string? reason)
    {
        byte[] said = Encoding.UTF8.GetBytes(reason ?? "");
        fixed (byte* at = said)
        {
            Close(socket, code, at, said.Length);
        }
    }

    /// <summary>The reason the other end closed with.</summary>
    internal static string CloseReason(int socket)
    {
        // A close frame's payload is at most 125 bytes, two of them the code.
        Span<byte> reason = stackalloc byte[123];
        int length;
        fixed (byte* at = reason)
        {
            length = CloseReason(socket, at, reason.Length);
        }

        return Encoding.UTF8.GetString(reason[..Math.Min(length, reason.Length)]);
    }

    /// <summary>Until a pollable of the page's is ready, which the wait then lets go of; canceled with the token.</summary>
    internal static Task Until(int pollable, CancellationToken cancellationToken) =>
        RegisterWasiPollableHandle(null, pollable, ownsPollable: true, cancellationToken);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "RegisterWasiPollableHandle")]
    private static extern Task RegisterWasiPollableHandle([UnsafeAccessorType(EventLoop)] object? loop, int handle, bool ownsPollable, CancellationToken cancellationToken);

    [DllImport(Module, EntryPoint = "open"), WasmImportLinkage]
    private static extern int Open(byte* url, int urlLength, byte* protocols, int protocolsLength, byte* leftOut, int leftOutLength);

    /// <summary>Where the socket has got to.</summary>
    internal static Opening State(int socket) => (Opening)StateOf(socket);

    [DllImport(Module, EntryPoint = "state"), WasmImportLinkage]
    private static extern int StateOf(int socket);

    /// <summary>A pollable ready once the socket is open, or will never be.</summary>
    [DllImport(Module, EntryPoint = "opened"), WasmImportLinkage]
    internal static extern int Opened(int socket);

    [DllImport(Module, EntryPoint = "protocol"), WasmImportLinkage]
    private static extern int Protocol(int socket, byte* name, int length);

    [DllImport(Module, EntryPoint = "send"), WasmImportLinkage]
    private static extern int Send(int socket, byte* message, int length, int binary);

    [DllImport(Module, EntryPoint = "receive"), WasmImportLinkage]
    private static extern int Receive(int socket, byte* into, int length, long* said);

    /// <summary>A pollable ready once there is something to receive: a message, a close, or the socket gone.</summary>
    [DllImport(Module, EntryPoint = "arrived"), WasmImportLinkage]
    internal static extern int Arrived(int socket);

    [DllImport(Module, EntryPoint = "close"), WasmImportLinkage]
    private static extern void Close(int socket, int code, byte* reason, int length);

    /// <summary>A pollable ready once the socket is closed, or gone.</summary>
    [DllImport(Module, EntryPoint = "closed"), WasmImportLinkage]
    internal static extern int Closed(int socket);

    /// <summary>The code the other end closed with, or the browser's for a close without one.</summary>
    [DllImport(Module, EntryPoint = "close-code"), WasmImportLinkage]
    internal static extern int CloseCode(int socket);

    [DllImport(Module, EntryPoint = "close-reason"), WasmImportLinkage]
    private static extern int CloseReason(int socket, byte* reason, int length);

    /// <summary>The socket let go of, closed if it was open: anything waiting on it is woken.</summary>
    [DllImport(Module, EntryPoint = "drop"), WasmImportLinkage]
    internal static extern void Drop(int socket);
}
