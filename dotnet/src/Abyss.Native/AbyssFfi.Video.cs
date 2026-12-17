using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary><see cref="abyss_video_track_text"/>: a sound track's name.</summary>
    public const uint VideoTrackName = 0;

    /// <summary><see cref="abyss_video_track_text"/>: a sound track's language.</summary>
    public const uint VideoTrackLanguage = 1;

    /// <summary><see cref="abyss_video_set_track"/>: leaves whether the track is muted as it is.</summary>
    public const uint VideoMutedKept = 2;

    /// <summary>Plays the video of the Video Player on <c>entity</c> from its start, as soon as it is found.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_play(nint world, ulong entity);

    /// <summary>Plays the video of the identity <c>videoLow</c> and <c>videoHigh</c> on the Video Player on <c>entity</c> from its start, which names it from then on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_play_file(nint world, ulong entity, ulong videoLow, ulong videoHigh);

    /// <summary>Holds the video of the Video Player on <c>entity</c> where it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_pause(nint world, ulong entity);

    /// <summary>Plays on the video of the Video Player on <c>entity</c> from where it is held; one at its end, or not playing, from its start.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_resume(nint world, ulong entity);

    /// <summary>Stops the video of the Video Player on <c>entity</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_stop(nint world, ulong entity);

    /// <summary>Moves the video of the Video Player on <c>entity</c> to <c>seconds</c> from its start.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_seek(nint world, ulong entity, double seconds);

    /// <summary>Writes where the video of the Video Player on <c>entity</c> is: 32 bytes, laid out as <c>AbyssVideoStatus</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_status(nint world, ulong entity, void* outStatus);

    /// <summary><see cref="abyss_video_preview_control"/>: plays on from where it is held; one at its end from its start.</summary>
    public const uint VideoPreviewPlay = 0;

    /// <summary><see cref="abyss_video_preview_control"/>: holds it where it is.</summary>
    public const uint VideoPreviewPause = 1;

    /// <summary><see cref="abyss_video_preview_control"/>: goes to <c>seconds</c> from its start.</summary>
    public const uint VideoPreviewSeek = 2;

    /// <summary><see cref="abyss_video_preview_control"/>: stops it, its last picture still shown.</summary>
    public const uint VideoPreviewClose = 3;

    /// <summary>Plays the video in a file anywhere in the paint texture <c>id</c>, for the editor alone, and writes what it holds: 32 bytes, laid out as <c>AbyssVideoStatus</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_preview_open(nint world, uint id, string path, void* outStatus);

    /// <summary>Asks the editor's video in the paint texture <c>id</c> to play, be held, go to <c>seconds</c> or stop, as <c>control</c> says (<see cref="VideoPreviewPlay"/> and on).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_preview_control(nint world, uint id, uint control, double seconds);

    /// <summary>Writes where the editor's video in the paint texture <c>id</c> is: 32 bytes, laid out as <c>AbyssVideoStatus</c>; fails saying why, for one that could not be played on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_preview_status(nint world, uint id, void* outStatus);

    /// <summary>
    /// Writes one sound track of the video of the Video Player on <c>entity</c>: 20 bytes, laid out as <c>AbyssVideoTrack</c>, and whether its video is
    /// found yet. A track of the video <c>videoLow</c> and <c>videoHigh</c> name, where they are not both zero: refused on a player that names another.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_track(nint world, ulong entity, uint track, ulong videoLow, ulong videoHigh, void* outTrack, uint* outKnown);

    /// <summary>Writes a sound track's name or language, as <c>which</c> says (<see cref="VideoTrackName"/> or <see cref="VideoTrackLanguage"/>); a track of a video as <see cref="abyss_video_track"/> takes it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_track_text(nint world, ulong entity, uint track, ulong videoLow, ulong videoHigh, uint which, byte* outText, uint capacity, uint* outWritten);

    /// <summary>
    /// Sets a sound track: its volume where <c>volume</c> is not below zero, and whether it is muted where <c>muted</c> is 0 or 1 rather than
    /// <see cref="VideoMutedKept"/>; a track of a video as <see cref="abyss_video_track"/> takes it.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_set_track(nint world, ulong entity, uint track, ulong videoLow, ulong videoHigh, float volume, uint muted);

    /// <summary>
    /// Plays a clip along with the video of the Video Player on <c>entity</c>, starting <c>start</c> seconds into the
    /// video, from a place and with options as <see cref="abyss_audio_play"/> takes them; writes the number it is.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_add_sound(
        nint world,
        ulong entity,
        ulong clip,
        float start,
        uint place,
        float* position,
        ulong on,
        void* options,
        ulong* outNumber);

    /// <summary>
    /// Writes what the video file at <c>path</c> holds, as lines of parts between tabs: its length, width and height;
    /// then each sound track's channels, rate, 1 where it plays by default or 0, language and name. No world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_describe(string path, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Takes away a sound played along with a video, stopping it; writes whether there was one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_video_remove_sound(nint world, ulong number, uint* outRemoved);
}
