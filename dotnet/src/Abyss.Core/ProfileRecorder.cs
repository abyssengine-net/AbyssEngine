namespace Abyss.Core;

/// <summary>Records profile records as they are taken from a world: whole ones, oldest first.</summary>
/// <param name="records">The records, valid for the call alone.</param>
internal delegate void ProfileRecords(ReadOnlySpan<byte> records);

/// <summary>
/// A world's frames recorded for the Profiler, the host's side with the engine's: what the editor's
/// Profiler does for its own world and a built game's link to the editor does for the game's.
/// </summary>
/// <remarks>Main thread, except for <see cref="Timings"/>, which schedules tell from theirs.</remarks>
internal sealed class ProfileRecorder
{
    private readonly HostProfile _host = new();
    private byte[] _taken = new byte[64 * 1024];

    /// <summary>What a schedule is told each system's runs while it records; see <see cref="Schedule.Timings"/>.</summary>
    internal ISystemTimings Timings => _host;

    /// <summary>
    /// Starts recording <paramref name="world"/>'s frames, the engine's side and the game's systems
    /// and sections, a new session started; or stops.
    /// </summary>
    internal void Record(World world, bool recording)
    {
        if (recording)
        {
            _host.Start();
        }
        else
        {
            _host.Stop();
        }

        world.RecordProfile(recording);
    }

    /// <summary>
    /// The host's frame of <paramref name="world"/> ended: what it took and counted told with the
    /// systems and sections timed since the last, then every record the engine finished given to
    /// <paramref name="read"/>.
    /// </summary>
    internal void Ended(World world, in HostFrame told, ProfileRecords read)
    {
        if (world.ProfileFrame() is { } timed)
        {
            world.PushProfile(timed.Session, EndHost(timed.Frame, timed.Session, told)!);
        }
        else
        {
            EndHost(null, 0, told);
        }

        while (true)
        {
            int written = world.TakeProfile(_taken, out int next);
            read(_taken.AsSpan(0, written));
            if (next == 0 || (written == 0 && next <= _taken.Length))
            {
                return;
            }

            if (next > _taken.Length)
            {
                _taken = new byte[Math.Max(next, _taken.Length * 2)];
            }
        }
    }

    /// <summary>
    /// The host's records of frame <paramref name="frame"/> of <paramref name="session"/>, which the
    /// engine passes on: the systems and sections timed since the last; null while the engine times
    /// no frame, and what was timed is let go.
    /// </summary>
    internal byte[]? EndHost(ulong? frame, uint session, in HostFrame told)
    {
        if (frame is not { } number)
        {
            _host.LetGo();
            return null;
        }

        return _host.Finish(number, session, told);
    }
}
