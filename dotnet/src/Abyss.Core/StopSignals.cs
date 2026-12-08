using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A game on a computer asked to stop by the terminal it was started from or by its system: Ctrl+C, Ctrl+Break, the
/// terminal closed, <c>SIGTERM</c>. The game answers on its next frame as it answers its window's close, asking to quit;
/// a second stop is let through and ends the process at once, so a game that holds its quit can still be stopped.
/// </summary>
/// <remarks>
/// A handler runs on a thread of the runtime's own, and the world is the game thread's alone, so a stop is only noted
/// here and taken on the frame (<see cref="TakeAsked"/>).
/// </remarks>
internal sealed class StopSignals : IDisposable
{
    private static readonly PosixSignal[] Stops = [PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGQUIT, PosixSignal.SIGHUP];

    private readonly List<PosixSignalRegistration> _registrations = [];
    private int _signals;
    private int _pending;

    /// <summary>Notes the stops it is told of (<see cref="Signaled"/>), listening for none itself: <see cref="Listen"/> listens.</summary>
    internal StopSignals()
    {
    }

    /// <summary>Listens for a stop where a game has a terminal and a system to be asked by - Windows, Linux, macOS - and is null elsewhere.</summary>
    public static StopSignals? Listen()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return null;
        }

        var signals = new StopSignals();
        foreach (PosixSignal stop in Stops)
        {
            signals._registrations.Add(PosixSignalRegistration.Create(stop, signals.Signaled));
        }

        return signals;
    }

    /// <summary>Whether a stop came since this was last asked: true once for it.</summary>
    public bool TakeAsked() => Interlocked.Exchange(ref _pending, 0) != 0;

    /// <summary>Notes a stop: the first held for the game to answer, a second let through to end the process.</summary>
    internal void Signaled(PosixSignalContext context)
    {
        context.Cancel = Interlocked.Increment(ref _signals) == 1;
        Volatile.Write(ref _pending, 1);
    }

    /// <summary>Stops listening: a stop after this ends the process as it would have.</summary>
    public void Dispose()
    {
        foreach (PosixSignalRegistration registration in _registrations)
        {
            registration.Dispose();
        }

        _registrations.Clear();
    }
}
