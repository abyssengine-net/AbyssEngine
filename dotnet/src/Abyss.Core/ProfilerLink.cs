using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net.WebSockets;
using System.Threading.Channels;

namespace Abyss.Core;

/// <summary>
/// A built game's link to the editor's Profiler: connected to the address Build And Run gives it, it
/// records while the editor asks it to and sends the editor its records, which the Profiler reads as
/// it reads its own world's.
/// </summary>
/// <remarks>
/// <para>
/// A WebSocket, which .NET has on every platform and a browser's page through the engine's own: the
/// editor sends one byte each time what it asks changes, <see cref="Recording"/> and
/// <see cref="TimingGpu"/>; the game a binary message of whole records each frame it records. The
/// address is the editor's, a path of its own for each game Build And Run starts, which the editor
/// knows the game by.
/// </para>
/// <para>
/// A game's build has it only where its build profile asks for the Profiler: without, its
/// <see cref="IsSupported"/> is false as the game is trimmed, and nothing of it is in the build.
/// </para>
/// <para>Main thread, except for what the editor sends, which arrives on the socket's own.</para>
/// </remarks>
internal sealed class ProfilerLink : IDisposable
{
    /// <summary>The switch a build sets false where its profile has no Profiler (<c>AbyssProfiler</c> in <c>Abyss.Game.targets</c>).</summary>
    internal const string Switch = "Abyss.Profiler";

    /// <summary>What names the editor's address on a game's command line.</summary>
    internal const string Option = "--profiler";

    /// <summary>What the editor asks: that the game record its frames.</summary>
    internal const byte Recording = 1;

    /// <summary>What the editor asks: that the GPU be timed with them.</summary>
    internal const byte TimingGpu = 2;

    private const string Source = "profiler";

    /// <summary>How many bytes of records may wait to be sent before the link is given up as too slow for them.</summary>
    private const long MostWaiting = 64L << 20;

    private readonly World _world;
    private readonly Schedule _schedule;
    private readonly ProfileRecorder _recorder = new();
    private readonly ProfileRecords _batched;
    private readonly ArrayBufferWriter<byte> _batch = new(64 * 1024);
    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly ClientWebSocket _socket = new();
    private readonly CancellationTokenSource _stop = new();
    private long _waiting;
    private int _asked;
    private bool _recording;
    private bool _gpu;
    private long _frames;
    private long _processBytes;
    private int _entities;
    private int _drawn;

    private ProfilerLink(World world, Schedule schedule)
    {
        _world = world;
        _schedule = schedule;
        _batched = records => _batch.Write(records);
    }

    /// <summary>Whether the game's build has the Profiler: true unless its build profile left it out.</summary>
    [FeatureSwitchDefinition(Switch)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(Switch, out bool supported) || supported;

    /// <summary>
    /// Connects <paramref name="world"/>, its systems run by <paramref name="schedule"/>, to the editor's
    /// Profiler at <paramref name="address"/>, a <c>ws://</c> address; null where the build has no
    /// Profiler, no address is given, or the one given is not one, which is said.
    /// </summary>
    internal static ProfilerLink? Start(World world, Schedule schedule, string? address)
    {
        if (!IsSupported || address is null)
        {
            return null;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? editor) || editor.Scheme is not ("ws" or "wss"))
        {
            Log.Write(LogSeverity.Warning, Source, $"the editor's Profiler is not at {address}, which is no ws:// address, so the game is not profiled");
            return null;
        }

        var link = new ProfilerLink(world, schedule);
        _ = link.Run(editor);
        return link;
    }

    /// <summary>
    /// The game's frame ended, its own code having taken <paramref name="gameMs"/> of it: recording
    /// started or stopped as the editor last asked, and while it records, what the frame took and
    /// counted told, and every record the engine finished sent.
    /// </summary>
    internal void FrameEnded(double gameMs)
    {
        int asked = Volatile.Read(ref _asked);
        bool recording = (asked & Recording) != 0;
        if (recording != _recording)
        {
            _recording = recording;
            _schedule.Timings = recording ? _recorder.Timings : null;
            _recorder.Record(_world, recording);
        }

        bool gpu = (asked & TimingGpu) != 0;
        if (gpu != _gpu)
        {
            _gpu = gpu;
            _world.TimeGpu(gpu);
        }

        if (!_recording)
        {
            return;
        }

        // The platform's count of the game's memory, its entities and what the cameras drew, every
        // tenth frame, as each walks what it counts. A page has no count of its memory.
        if (_frames++ % 10 == 0)
        {
            _processBytes = Browser.IsHost ? 0 : Environment.WorkingSet;
            _entities = _world.EntityCount;
            _drawn = (int)_world.VisibleCount();
        }

        _recorder.Ended(
            _world,
            new HostFrame(HostFrame.Ns(gameMs), 0, GC.GetTotalMemory(false), _processBytes, _entities, _drawn, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)),
            _batched);
        if (_batch.WrittenCount == 0)
        {
            return;
        }

        byte[] message = _batch.WrittenSpan.ToArray();
        _batch.ResetWrittenCount();
        if (Interlocked.Add(ref _waiting, message.Length) > MostWaiting)
        {
            Log.Write(LogSeverity.Warning, Source, $"the editor's Profiler takes the game's records slower than the game makes them, {MostWaiting >> 20} MB of them waiting, so the game is no longer profiled");
            _stop.Cancel();
            return;
        }

        // The link ended since the editor last asked: the frame is let go.
        if (!_outgoing.Writer.TryWrite(message))
        {
            Interlocked.Add(ref _waiting, -message.Length);
        }
    }

    /// <summary>Lets go of the link; the editor sees the game gone.</summary>
    public void Dispose()
    {
        _outgoing.Writer.TryComplete();
        _stop.Cancel();
        _socket.Abort();
        _socket.Dispose();
    }

    /// <summary>Connects, then sends the records as they come and hears what the editor asks, until either side ends it.</summary>
    private async Task Run(Uri editor)
    {
        string where = editor.GetLeftPart(UriPartial.Authority);
        CancellationToken stop = _stop.Token;
        try
        {
            // Straight to it: the editor is on this computer, its network, or the other end of a USB cable.
            _socket.Options.Proxy = null;
            await _socket.ConnectAsync(editor, stop).ConfigureAwait(false);
            Log.Write(LogSeverity.Info, Source, $"profiled by the editor at {where}");
            _ = Hear(stop);
            await foreach (byte[] message in _outgoing.Reader.ReadAllAsync(stop).ConfigureAwait(false))
            {
                await _socket.SendAsync(message, WebSocketMessageType.Binary, endOfMessage: true, stop).ConfigureAwait(false);
                Interlocked.Add(ref _waiting, -message.Length);
            }

            // The editor closed the link, which ended the sending: its close answered, so it ends well.
            if (_socket.State == WebSocketState.CloseReceived)
            {
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, stop).ConfigureAwait(false);
            }
        }
        catch (Exception refused) when ((refused is WebSocketException or IOException or InvalidOperationException) && !stop.IsCancellationRequested)
        {
            Log.Write(LogSeverity.Warning, Source, $"the editor's Profiler at {where} could not be reached, or went: {refused.Message}");
        }
        catch (Exception ended) when (ended is OperationCanceledException or ObjectDisposedException or WebSocketException or IOException or InvalidOperationException)
        {
            // The game ended the link, or the editor did.
        }
        finally
        {
            Volatile.Write(ref _asked, 0);
            _outgoing.Writer.TryComplete();
        }
    }

    /// <summary>What the editor asks, a byte a message, until it closes the link, which ends the sending, and its close is answered.</summary>
    private async Task Hear(CancellationToken stop)
    {
        byte[] told = new byte[16];
        try
        {
            while (true)
            {
                ValueWebSocketReceiveResult heard = await _socket.ReceiveAsync(told.AsMemory(), stop).ConfigureAwait(false);
                if (heard.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                if (heard.EndOfMessage && heard.Count > 0)
                {
                    Volatile.Write(ref _asked, told[heard.Count - 1]);
                }
            }

            Log.Write(LogSeverity.Info, Source, "the editor's Profiler closed its link to the game");
        }
        catch (Exception ended) when (ended is OperationCanceledException or ObjectDisposedException or WebSocketException or IOException)
        {
            // The link ended from this side, or broke, which the sending says.
        }
        finally
        {
            // The sending ended, not cancelled: a socket's operation cancelled aborts the socket, and
            // the editor's close would go unanswered.
            Volatile.Write(ref _asked, 0);
            _outgoing.Writer.TryComplete();
        }
    }
}
