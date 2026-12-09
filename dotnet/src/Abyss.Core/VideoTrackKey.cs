namespace Abyss.Core;

/// <summary>
/// A sound track of a video, as the build writes a key of each from the video's sidecar:
/// <c>Addresses.Cutscenes.Intro.Tracks.Music</c>, which <see cref="WorldVideos"/> mutes or sets by. A
/// track taken out of the video is then a build error where its key is used, and a key used on a
/// player showing another video is refused, rather than a number that sets another track.
/// </summary>
/// <param name="Name">What the video calls it; empty for nothing.</param>
/// <param name="Index">Its place among the video's sound tracks, from 0, as the Inspector shows them.</param>
/// <param name="Video">The identity of the video it is a track of, thirty-two hexadecimal digits.</param>
public readonly record struct VideoTrackKey(string Name, int Index, string Video);
