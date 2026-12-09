using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A video in the Inspector: how long it is, its picture's size, and its sound tracks by the numbers a Video
/// Player's tracks are set by in code, each with its name, its language, its channels and whether it plays by
/// default. Read from the file's header as it is selected; nothing is decoded.
/// </summary>
public sealed class VideoFileViewModel : InspectedFileViewModel
{
    /// <summary>Reads what the video holds.</summary>
    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="onDisk">The whole path to the file.</param>
    public VideoFileViewModel(string path, string onDisk)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(onDisk);
        Path = path;
        try
        {
            Description = VideoFiles.Describe(onDisk);
        }
        catch (AbyssException refused)
        {
            Problem = refused.Message;
        }
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "Video";

    /// <summary>What the video holds; null where it could not be read.</summary>
    public VideoDescription? Description { get; }

    /// <summary>Why it could not be read; null where it was.</summary>
    public string? Problem { get; }

    /// <summary>A length in seconds as minutes, seconds and hundredths: <c>1:01.44</c>.</summary>
    public static string LengthOf(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)span.TotalMinutes}:{span.Seconds:00}.{span.Milliseconds / 10:00}";
    }

    /// <summary>What a sound track is, as a row says it: its channels and rate, and its language where it has one.</summary>
    public static string DescriptionOf(VideoTrack track)
    {
        string channels = track.Channels switch
        {
            1 => "Mono",
            2 => "Stereo",
            _ => $"{track.Channels} channels",
        };
        string rate = $"{track.SampleRate / 1000.0:0.#} kHz";
        string language = track.Language is { Length: > 0 } said && said != "und" ? $", {said}" : string.Empty;
        return $"{channels}, {rate}{language}";
    }
}
