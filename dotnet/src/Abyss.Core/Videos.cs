using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Whether a Video Player's video plays.</summary>
public enum VideoState
{
    /// <summary>Not playing: never played, or stopped.</summary>
    Stopped = 0,

    /// <summary>Asked to play, and waiting for its video to be found and its first picture decoded.</summary>
    Waiting = 1,

    /// <summary>Playing, its picture and its sound moving on.</summary>
    Playing = 2,

    /// <summary>Held where it is, its picture shown.</summary>
    Paused = 3,

    /// <summary>At its end, not looping; it shows its last picture until it plays again.</summary>
    Ended = 4,
}

/// <summary>One of a video's sound tracks.</summary>
/// <param name="Name">Its name, as the file has it; empty where it has none.</param>
/// <param name="Language">Its language, as the file has it: <c>und</c> where it says none.</param>
/// <param name="Channels">How many channels it has.</param>
/// <param name="SampleRate">Its samples a second.</param>
/// <param name="PlaysByDefault">Whether the file plays it by default; the others start muted.</param>
/// <param name="Volume">How loud it is, from 0, as <see cref="WorldVideos.SetTrackVolume(ulong, int, float)"/> set it: 1 otherwise.</param>
/// <param name="Muted">Whether it is muted, as <see cref="WorldVideos.SetTrackMuted(ulong, int, bool)"/> set it, or as the file says otherwise.</param>
public readonly record struct VideoTrack(string Name, string Language, int Channels, int SampleRate, bool PlaysByDefault, float Volume, bool Muted);

/// <summary>A sound played along with a video, from <see cref="WorldVideos.AddSound"/>.</summary>
/// <param name="Id">The engine's number for it.</param>
public readonly record struct VideoSound(ulong Id);

/// <summary>The world's Video Players, from code: their videos played, held, sought and stopped, their sound tracks muted and set, and sounds played along with them.</summary>
/// <remarks>
/// <para>
/// A Video Player plays an MP4 into a render texture, which a material, a sprite or a UI image shows. Its video's
/// sound tracks are heard through the engine's audio, on its Output bus, from where it is; each can be muted or set
/// louder or softer on its own, and a track the file does not play by default starts muted. Track settings are kept
/// for the player, so a track muted before its video starts stays muted as it does, until code plays another video on
/// it. An addressable video has a key the build writes, <c>Addresses.Cutscenes.Intro</c>, which <see cref="Play(ulong, VideoAddress)"/>
/// plays, with a key for each of its sound tracks: <c>Addresses.Cutscenes.Intro.Tracks.Music</c>.
/// </para>
/// <para>
/// A sound kept apart from its video plays along with it: an Audio Source whose Video names the player, or a clip
/// <see cref="AddSound"/> adds. It starts as the video reaches it, holds, seeks and stops with the video, and keeps in
/// step with it. Every call takes the entity the Video Player is on.
/// </para>
/// </remarks>
/// <param name="world">The world the players are in.</param>
public readonly unsafe struct WorldVideos(World world)
{
    /// <summary>Plays the player's video from its start, as soon as it is found; what it played before stops.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Play(ulong player) => Call(&AbyssFfi.abyss_video_play, player);

    /// <summary>
    /// Plays <paramref name="video"/> on the player from its start, as soon as it is found: the player's Video is it from
    /// then on, and what it played before stops. Its sound tracks as code set them for another video are forgotten.
    /// </summary>
    /// <param name="player">The entity the Video Player is on.</param>
    /// <param name="video">The video's key: <c>Addresses.Cutscenes.Intro</c>.</param>
    /// <exception cref="ArgumentException">No video has the key's address.</exception>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Play(ulong player, VideoAddress video)
    {
        ArgumentNullException.ThrowIfNull(video);
        AssetGuid id = world.IdOf(video);
        if (!id.Known)
        {
            throw new ArgumentException($"No video has the address '{video.Address}'.", nameof(video));
        }

        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_play_file(world.CheckedHandle, player, id.Low, id.High));
        }
    }

    /// <summary>Holds the player's video where it is.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Pause(ulong player) => Call(&AbyssFfi.abyss_video_pause, player);

    /// <summary>Plays on the player's video from where it is held; one at its end, or not playing, from its start.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Resume(ulong player) => Call(&AbyssFfi.abyss_video_resume, player);

    /// <summary>Stops the player's video; its picture stays where it was drawn.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Stop(ulong player) => Call(&AbyssFfi.abyss_video_stop, player);

    /// <summary>Moves the player's video to <paramref name="seconds"/> from its start, playing or held as it was.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public void Seek(ulong player, double seconds)
    {
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_seek(world.CheckedHandle, player, seconds));
        }
    }

    /// <summary>Whether the player's video plays.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public VideoState StateOf(ulong player) => (VideoState)Status(player).State;

    /// <summary>Whether the player's video is playing, or waiting to.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public bool IsPlaying(ulong player) => StateOf(player) is VideoState.Playing or VideoState.Waiting;

    /// <summary>How far into its video the player is, in seconds.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public double TimeOf(ulong player) => Status(player).Time;

    /// <summary>How long the player's video is, in seconds; 0 until it is found.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public double LengthOf(ulong player) => Status(player).Length;

    /// <summary>The size of the player's video's picture, in pixels; zero until it is found.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public Vector2 SizeOf(ulong player)
    {
        NativeVideoStatus status = Status(player);
        return new Vector2(status.Width, status.Height);
    }

    /// <summary>How many sound tracks the player's video has; 0 until it is found.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player.</exception>
    public int TrackCountOf(ulong player) => (int)Status(player).Tracks;

    /// <summary>One of the player's video's sound tracks, by its place among them in the file; null until its video is found.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its video has no such track.</exception>
    public VideoTrack? TrackOf(ulong player, int track) => Track(player, track, AssetGuid.None);

    /// <summary>One of the player's video's sound tracks, by its key: <c>Addresses.Cutscenes.Intro.Tracks.Music</c>; null until its video is found.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its Video is another than the key's.</exception>
    public VideoTrack? TrackOf(ulong player, VideoTrackKey track) => Track(player, track.Index, AssetGuid.Parse(track.Video));

    /// <summary>Mutes one of the player's video's sound tracks, or lets it be heard; kept for the player whether its video plays yet or not.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its video has no such track.</exception>
    public void SetTrackMuted(ulong player, int track, bool muted) => SetTrack(player, track, AssetGuid.None, -1f, muted ? 1u : 0u);

    /// <summary>Mutes one of the player's video's sound tracks by its key, <c>Addresses.Cutscenes.Intro.Tracks.Music</c>, or lets it be heard; kept as <see cref="SetTrackMuted(ulong, int, bool)"/> is.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its Video is another than the key's.</exception>
    public void SetTrackMuted(ulong player, VideoTrackKey track, bool muted) =>
        SetTrack(player, track.Index, AssetGuid.Parse(track.Video), -1f, muted ? 1u : 0u);

    /// <summary>Sets how loud one of the player's video's sound tracks is, from 0, silent, to 1, as the file has it; kept for the player as <see cref="SetTrackMuted(ulong, int, bool)"/> is.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its video has no such track.</exception>
    public void SetTrackVolume(ulong player, int track, float volume)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume);
        SetTrack(player, track, AssetGuid.None, volume, AbyssFfi.VideoMutedKept);
    }

    /// <summary>Sets how loud one of the player's video's sound tracks is by its key, <c>Addresses.Cutscenes.Intro.Tracks.Music</c>, from 0, silent, to 1, as the file has it.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, or its Video is another than the key's.</exception>
    public void SetTrackVolume(ulong player, VideoTrackKey track, float volume)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume);
        SetTrack(player, track.Index, AssetGuid.Parse(track.Video), volume, AbyssFfi.VideoMutedKept);
    }

    /// <summary>
    /// Plays a clip along with the player's video, as a 2D sound, starting <paramref name="at"/> seconds into the
    /// video: started as the video reaches it, and held, sought and stopped with it. What it is, to take it away by.
    /// </summary>
    /// <exception cref="AbyssException">The entity has no Video Player, the clip id names no clip, or the world has no sound.</exception>
    public VideoSound AddSound(ulong player, AudioClipId clip, double at = 0, PlayOptions? options = null) =>
        Added(player, clip, at, Nowhere, 0, options);

    /// <summary>Plays a clip along with the player's video as <see cref="AddSound"/> does, heard from an entity in the world.</summary>
    /// <exception cref="AbyssException">The entity has no Video Player, the clip id names no clip, the entity heard from does not exist, or the world has no sound.</exception>
    public VideoSound AddSoundOn(ulong player, ulong entity, AudioClipId clip, double at = 0, PlayOptions? options = null) =>
        Added(player, clip, at, On, entity, options);

    /// <summary>Takes away a sound played along with a video, stopping it; whether it was there.</summary>
    public bool RemoveSound(VideoSound sound)
    {
        uint removed;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_remove_sound(world.CheckedHandle, sound.Id, &removed));
        }

        return removed != 0;
    }

    private const uint Nowhere = 0;
    private const uint On = 2;

    private VideoSound Added(ulong player, AudioClipId clip, double at, uint place, ulong entity, PlayOptions? options)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(at);
        NativePlayOptions given = world.Audio.NativeOf(options);
        ulong number;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_video_add_sound(world.CheckedHandle, player, clip.Value, (float)at, place, null, entity, &given, &number));
        }

        return new VideoSound(number);
    }

    /// <summary>A sound track of the player's video, one of the video <paramref name="of"/> where it is known.</summary>
    private VideoTrack? Track(ulong player, int track, AssetGuid of)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(track);
        NativeVideoTrack said;
        uint known;
        string name;
        string language;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_track(world.CheckedHandle, player, (uint)track, of.Low, of.High, &said, &known));
            if (known == 0)
            {
                return null;
            }

            nint handle = world.CheckedHandle;
            name = NativeText.Read((byte* buffer, uint capacity, uint* needed) =>
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_track_text(handle, player, (uint)track, of.Low, of.High, AbyssFfi.VideoTrackName, buffer, capacity, needed)));
            language = NativeText.Read((byte* buffer, uint capacity, uint* needed) =>
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_track_text(handle, player, (uint)track, of.Low, of.High, AbyssFfi.VideoTrackLanguage, buffer, capacity, needed)));
        }

        return new VideoTrack(name, language, (int)said.Channels, (int)said.Rate, said.ByDefault != 0, said.Volume, said.Muted != 0);
    }

    private void SetTrack(ulong player, int track, AssetGuid of, float volume, uint muted)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(track);
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_set_track(world.CheckedHandle, player, (uint)track, of.Low, of.High, volume, muted));
        }
    }

    private void Call(delegate*<nint, ulong, int> call, ulong player)
    {
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(call(world.CheckedHandle, player));
        }
    }

    private NativeVideoStatus Status(ulong player)
    {
        NativeVideoStatus status;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_video_status(world.CheckedHandle, player, &status));
        }

        return status;
    }
}

/// <summary>Laid out as <c>AbyssVideoStatus</c> is, 32 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativeVideoStatus
{
    public uint State;
    public uint Width;
    public uint Height;
    public uint Tracks;
    public double Time;
    public double Length;
}

/// <summary>Laid out as <c>AbyssVideoTrack</c> is, 20 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativeVideoTrack
{
    public uint Channels;
    public uint Rate;
    public uint ByDefault;
    public uint Muted;
    public float Volume;
}

public sealed partial class World
{
    /// <summary>The world's Video Players, from code: see <see cref="WorldVideos"/>.</summary>
    public WorldVideos Videos => new(this);
}
