using Abyss.Native;

namespace Abyss.Core;

/// <remarks>The engine's side of each frame's time, for the Profiler; see <c>abyss_core::profile</c>.</remarks>
public sealed unsafe partial class World
{
    /// <summary>
    /// Starts recording the engine's side of each frame's time, what was kept before let go and a
    /// new session started, or stops it. Nothing is timed until the frame loop runs.
    /// </summary>
    internal void RecordProfile(bool recording)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_record(_handle, recording ? 1u : 0u));
    }

    /// <summary>
    /// Has the GPU's time recorded with the rest while recording, by camera and by pass, or not.
    /// While it is, each camera's passes are recorded on one thread.
    /// </summary>
    internal void TimeGpu(bool wanted)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_gpu(_handle, wanted ? 1u : 0u));
    }

    /// <summary>The number of the frame being timed and the session it is in, which the host's own records of it are given with; null while none is.</summary>
    internal (ulong Frame, uint Session)? ProfileFrame()
    {
        ThrowIfDisposed();
        ulong frame;
        uint session;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_frame(_handle, &frame, &session, &found));
        return found != 0 ? (frame, session) : null;
    }

    /// <summary>
    /// Takes the profile's records not taken yet, oldest first, as many whole ones as fit in
    /// <paramref name="into"/>: how many bytes it wrote, and in <paramref name="next"/> how long the
    /// next record left is, 0 where none is; one longer than <paramref name="into"/> needs more room.
    /// </summary>
    internal int TakeProfile(Span<byte> into, out int next)
    {
        ThrowIfDisposed();
        uint written;
        uint left;
        fixed (byte* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_profile_take(_handle, buffer, (uint)into.Length, &written, &left));
        }

        next = (int)left;
        return (int)written;
    }

    /// <summary>
    /// Passes on the host's own records of its side of the frames, written for
    /// <paramref name="session"/>, into the profile's records; none while that session is not the
    /// one recording.
    /// </summary>
    /// <exception cref="AbyssException">Bytes that are not whole records of the host's kinds (<see cref="AbyssStatus.InvalidProfile"/>).</exception>
    internal void PushProfile(uint session, ReadOnlySpan<byte> records)
    {
        ThrowIfDisposed();
        fixed (byte* bytes = records)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_profile_push(_handle, session, bytes, (uint)records.Length));
        }
    }
}
