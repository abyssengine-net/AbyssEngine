using Abyss.Native;

namespace Abyss.Core;

/// <summary>Where one of the editor's own videos is, and what its file holds.</summary>
/// <param name="State">Whether it plays: <see cref="VideoState.Stopped"/> where none plays in its texture, <see cref="VideoState.Waiting"/> until its first picture comes.</param>
/// <param name="Time">How far into it it is, in seconds.</param>
/// <param name="Length">How long it is, in seconds.</param>
/// <param name="Width">Its picture's width, in pixels.</param>
/// <param name="Height">Its picture's height, in pixels.</param>
public readonly record struct VideoPreviewStatus(VideoState State, double Time, double Length, int Width, int Height);

/// <summary>
/// The editor's own videos: a video file anywhere, no asset of the game's, played into a paint texture the editor's
/// panels draw, as the Package Manager plays a store page's video.
/// </summary>
/// <remarks>
/// Each is decoded by the platform's decoders and drawn as a Video Player's video is, but on the real clock, so it plays
/// whether the game plays, is held or is edited; its sound is heard as a 2D sound. Each is known by the paint texture it
/// is shown in, which shows its last picture once it is closed. A game's executable has none: every call there fails
/// with <see cref="AbyssStatus.NotInBuiltGame"/>.
/// </remarks>
/// <param name="world">The world that plays them.</param>
internal readonly unsafe struct WorldVideoPreviews(World world)
{
    /// <summary>
    /// Plays the video in <paramref name="file"/> in the paint texture <paramref name="texture"/> from its start, as soon
    /// as its first picture comes, in place of what played there; says what the file holds.
    /// </summary>
    /// <param name="texture">The paint texture it is shown in, which batches name.</param>
    /// <param name="file">The file's whole path: an MP4, H.264 with AAC sound.</param>
    /// <exception cref="AbyssException">The file cannot be read or holds no picture, or in a game's executable (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public VideoPreviewStatus Open(uint texture, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        NativeVideoStatus status;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_preview_open(world.CheckedHandle, texture, Path.GetFullPath(file), &status));
        }

        return StatusOf(status);
    }

    /// <summary>Plays on the video in <paramref name="texture"/> from where it is held; one at its end from its start.</summary>
    /// <exception cref="AbyssException">No video plays there.</exception>
    public void Play(uint texture) => Control(texture, AbyssFfi.VideoPreviewPlay, 0);

    /// <summary>Holds the video in <paramref name="texture"/> where it is, its picture shown.</summary>
    /// <exception cref="AbyssException">No video plays there.</exception>
    public void Pause(uint texture) => Control(texture, AbyssFfi.VideoPreviewPause, 0);

    /// <summary>Moves the video in <paramref name="texture"/> to <paramref name="seconds"/> from its start, playing or held as it was.</summary>
    /// <exception cref="AbyssException">No video plays there.</exception>
    public void Seek(uint texture, double seconds) => Control(texture, AbyssFfi.VideoPreviewSeek, seconds);

    /// <summary>Stops the video in <paramref name="texture"/>, its decoder and its sound let go of; its last picture stays shown there. One not there is nothing.</summary>
    public void Close(uint texture) => Control(texture, AbyssFfi.VideoPreviewClose, 0);

    /// <summary>Where the video in <paramref name="texture"/> is.</summary>
    /// <exception cref="AbyssException">It could not be played on, saying why.</exception>
    public VideoPreviewStatus StatusOf(uint texture)
    {
        NativeVideoStatus status;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_preview_status(world.CheckedHandle, texture, &status));
        }

        return StatusOf(status);
    }

    private static VideoPreviewStatus StatusOf(NativeVideoStatus status) =>
        new((VideoState)status.State, status.Time, status.Length, (int)status.Width, (int)status.Height);

    private void Control(uint texture, uint control, double seconds)
    {
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_preview_control(world.CheckedHandle, texture, control, seconds));
        }
    }
}

public sealed partial class World
{
    /// <summary>The editor's own videos: see <see cref="WorldVideoPreviews"/>.</summary>
    internal WorldVideoPreviews VideoPreviews => new(this);
}
