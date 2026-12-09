using System.Globalization;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What a video file holds, as <see cref="VideoFiles.Describe"/> reads it.</summary>
/// <param name="Length">How long it is, in seconds.</param>
/// <param name="Width">Its picture's width, in pixels; 0 for a video of sound alone.</param>
/// <param name="Height">Its picture's height, in pixels; 0 for a video of sound alone.</param>
/// <param name="Tracks">Its sound tracks, in the file's order: what a Video Player's tracks are numbered by.</param>
public sealed record VideoDescription(double Length, int Width, int Height, IReadOnlyList<VideoTrack> Tracks);

/// <summary>Video files: an MP4, which a Video Player plays into a render texture.</summary>
/// <remarks>
/// A video is played from its own file by the platform's own decoder, never read into memory, so it
/// can be as long as it needs. H.264 pictures with AAC sound play everywhere. See
/// <c>abyss_core::video</c>.
/// </remarks>
public static class VideoFiles
{
    /// <summary>The extensions a video file has.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".mp4", ".m4v"];

    /// <summary>Whether the file at <paramref name="path"/> is a video, by its extension.</summary>
    /// <param name="path">A file's path or name.</param>
    public static bool Is(string path) =>
        Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What the video file at <paramref name="path"/> holds, read by the engine from its header: its length, its
    /// picture's size and its sound tracks, each with whether it plays by default. Nothing is decoded.
    /// </summary>
    /// <param name="path">The file's whole path.</param>
    /// <exception cref="AbyssException">The file cannot be opened, or holds no MP4.</exception>
    public static unsafe VideoDescription Describe(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string text = NativeText.Read((byte* buffer, uint capacity, uint* needed) =>
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_describe(path, buffer, capacity, needed)));
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string[] movie = lines[0].Split('\t');
        List<VideoTrack> tracks = [];
        foreach (string line in lines.Skip(1))
        {
            string[] parts = line.Split('\t');
            bool byDefault = parts[2] == "1";
            tracks.Add(new VideoTrack(
                parts[4],
                parts[3],
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                int.Parse(parts[1], CultureInfo.InvariantCulture),
                byDefault,
                1f,
                !byDefault));
        }

        return new VideoDescription(
            double.Parse(movie[0], CultureInfo.InvariantCulture),
            int.Parse(movie[1], CultureInfo.InvariantCulture),
            int.Parse(movie[2], CultureInfo.InvariantCulture),
            tracks);
    }
}
