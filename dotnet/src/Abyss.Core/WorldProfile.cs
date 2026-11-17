using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A frame of the main thread's as the engine timed it, for the editor's Profiler: its number,
/// when it started and how long it took — to the next one's start — and of that how long each of
/// Bevy's main schedules took, and how long the host's frame and its fixed steps took within them.
/// Times in nanoseconds, from when recording started.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::profile::ProfiledFrame</c> is.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ProfiledFrame
{
    /// <summary>How many main schedules a frame times each of; any after them are timed as the last.</summary>
    public const int MaxStages = 16;

    /// <summary>Its number: Bevy's frame count as it started.</summary>
    public readonly ulong Frame;

    /// <summary>When it started.</summary>
    public readonly ulong StartedNs;

    /// <summary>How long it took, to the next frame's start.</summary>
    public readonly ulong TotalNs;

    /// <summary>How long the host's frame took.</summary>
    public readonly ulong HostNs;

    /// <summary>How long the host's fixed steps took, together.</summary>
    public readonly ulong FixedHostNs;

    /// <summary>How many fixed steps it took.</summary>
    public readonly uint FixedSteps;

    /// <summary>How many of <see cref="StagesNs"/> are its schedules'.</summary>
    public readonly uint StageCount;

    /// <summary>How long each main schedule took, in <see cref="World.ProfilePartName"/>'s order.</summary>
    public readonly ProfileStages StagesNs;
}

/// <summary>How long each of a frame's main schedules took; see <see cref="ProfiledFrame.StagesNs"/>.</summary>
[InlineArray(ProfiledFrame.MaxStages)]
public struct ProfileStages
{
    private ulong _first;
}

/// <summary>
/// The render thread's drawing of a frame, as the engine timed it: the frame it draws, when it
/// started and how long it took, and how long each of its parts took — up to the window's next
/// image, the wait for it, the frame's draws worked out, drawn and presented, and what is put away
/// after.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::profile::ProfiledRender</c> is.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ProfiledRender
{
    /// <summary>How many parts its time is told in.</summary>
    public const int PartCount = 5;

    /// <summary>The part that is the window's wait for the display's next image.</summary>
    public const int WaitPart = 1;

    /// <summary>The frame it draws.</summary>
    public readonly ulong Frame;

    /// <summary>When it started.</summary>
    public readonly ulong StartedNs;

    /// <summary>How long it took.</summary>
    public readonly ulong TotalNs;

    /// <summary>How long each part took, in <see cref="World.ProfilePartName"/>'s order.</summary>
    public readonly RenderParts PartsNs;
}

/// <summary>How long each part of a drawing took; see <see cref="ProfiledRender.PartsNs"/>.</summary>
[InlineArray(ProfiledRender.PartCount)]
public struct RenderParts
{
    private ulong _first;
}

/// <summary>Which of a profile's parts a name is asked of.</summary>
public enum ProfilePart : uint
{
    /// <summary>One of a frame's main schedules.</summary>
    Stage = 0,

    /// <summary>One of the render thread's parts.</summary>
    Render = 1,
}

/// <remarks>The engine's side of each frame's time, for the editor's Profiler; see <c>abyss_core::profile</c>.</remarks>
public sealed unsafe partial class World
{
    /// <summary>
    /// Starts recording the engine's side of each frame's time, what was kept before forgotten, or
    /// stops it. Nothing is timed until the frame loop runs.
    /// </summary>
    public void RecordProfile(bool recording)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_record(_handle, recording ? 1u : 0u),
            nameof(AbyssFfi.abyss_profile_record));
    }

    /// <summary>The number of the frame being timed, which <see cref="TakeProfiledFrames"/> gives later; null while none is.</summary>
    public ulong? ProfileFrame()
    {
        ThrowIfDisposed();
        ulong frame;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_frame(_handle, &frame, &found),
            nameof(AbyssFfi.abyss_profile_frame));
        return found != 0 ? frame : null;
    }

    /// <summary>Takes the frames timed and not taken yet, oldest first, as many as <paramref name="into"/> holds.</summary>
    /// <returns>How many it took.</returns>
    public int TakeProfiledFrames(Span<ProfiledFrame> into)
    {
        ThrowIfDisposed();
        uint written;
        fixed (ProfiledFrame* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_profile_frames(_handle, buffer, (uint)into.Length, &written),
                nameof(AbyssFfi.abyss_profile_frames));
        }

        return (int)written;
    }

    /// <summary>Takes the render thread's drawings timed and not taken yet, oldest first, as many as <paramref name="into"/> holds.</summary>
    /// <returns>How many it took.</returns>
    public int TakeProfiledRenders(Span<ProfiledRender> into)
    {
        ThrowIfDisposed();
        uint written;
        fixed (ProfiledRender* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_profile_renders(_handle, buffer, (uint)into.Length, &written),
                nameof(AbyssFfi.abyss_profile_renders));
        }

        return (int)written;
    }

    /// <summary>What part <paramref name="index"/> of a profile is called; empty for one past them.</summary>
    public string ProfilePartName(ProfilePart kind, int index)
    {
        ThrowIfDisposed();
        uint needed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_profile_part_name(_handle, (uint)kind, (uint)index, null, 0, &needed),
            nameof(AbyssFfi.abyss_profile_part_name));
        if (needed <= 1)
        {
            return string.Empty;
        }

        var bytes = new byte[needed];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_profile_part_name(_handle, (uint)kind, (uint)index, buffer, needed, &needed),
                nameof(AbyssFfi.abyss_profile_part_name));
        }

        return Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
    }
}
