namespace Abyss.Editor.ViewModels;

/// <summary>
/// What AI agents do with the editor: where they reach it, and the tool they called last, which the
/// status line shows while one is at work, so the person at the editor knows why it changes.
/// </summary>
/// <remarks>Told from the threads agents' calls arrive on, read from the editor's: every member is safe from any thread.</remarks>
public sealed class AgentActivity
{
    /// <summary>How long after its last call an agent still counts as at work: they call in bursts, with thinking between.</summary>
    public static readonly TimeSpan Lingers = TimeSpan.FromSeconds(30);

    private AgentAddress? _address;
    private string? _tool;
    private int _running;
    private long _ended = long.MinValue;

    /// <summary>Where agents reach the editor, once it answers them; null before, or when it could not.</summary>
    public AgentAddress? Address
    {
        get => Volatile.Read(ref _address);
        set => Volatile.Write(ref _address, value);
    }

    /// <summary>The tool an agent called last, by its name (<c>inspect</c>); null before any call.</summary>
    public string? Tool => Volatile.Read(ref _tool);

    /// <summary>An agent called <paramref name="tool"/>; <see cref="Ended"/> follows once it is answered.</summary>
    public void Called(string tool)
    {
        Volatile.Write(ref _tool, tool);
        Interlocked.Increment(ref _running);
    }

    /// <summary>A call <see cref="Called"/> told of is answered, or failed.</summary>
    public void Ended()
    {
        Volatile.Write(ref _ended, Environment.TickCount64);
        Interlocked.Decrement(ref _running);
    }

    /// <summary>
    /// Whether an agent is at work at <paramref name="now"/>, on <see cref="Environment.TickCount64"/>'s
    /// clock: a call running, or one answered less than <see cref="Lingers"/> before.
    /// </summary>
    public bool Busy(long now)
    {
        if (Volatile.Read(ref _running) > 0)
        {
            return true;
        }

        // Never ended is never at work: taken from now, the first value would overflow to a time just past.
        long ended = Volatile.Read(ref _ended);
        return ended != long.MinValue && now - ended < (long)Lingers.TotalMilliseconds;
    }
}
