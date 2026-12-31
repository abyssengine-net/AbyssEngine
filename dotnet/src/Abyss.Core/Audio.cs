using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>The id of a sound clip the engine loaded. See <see cref="MeshId"/>.</summary>
/// <remarks>
/// A clip is a file of the project's - WAV, OGG Vorbis, MP3 or FLAC - or its entry in a pack, played
/// by <see cref="WorldAudio.Play(AudioClipId, PlayOptions?)"/> and its kin, as often as asked and
/// all at once if asked.
/// </remarks>
/// <param name="Value">The engine's id.</param>
[ProcessLocal]
public readonly record struct AudioClipId(ulong Value)
{
    /// <summary>No clip.</summary>
    public static AudioClipId None => default;

    /// <summary>Whether this names no clip.</summary>
    public bool IsNone => Value == 0;

    /// <summary>The id as a person reads it: <c>sound clip 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>
/// A sound a game asked for, by the number it was given: what it is asked to stop, pause, resume or
/// change, and asked whether it still plays. Plain data, so a component can keep one.
/// </summary>
/// <param name="Id">The engine's number for it; zero is none.</param>
[ProcessLocal]
public readonly record struct Sound(ulong Id)
{
    /// <summary>No sound.</summary>
    public static Sound None => default;

    /// <summary>Whether this names no sound.</summary>
    public bool IsNone => Id == 0;
}

/// <summary>How far along a sound is.</summary>
public enum SoundState : uint
{
    /// <summary>Over, stopped, or never asked for.</summary>
    Stopped = 0,

    /// <summary>Asked for, and waiting for its clip to land.</summary>
    Waiting = 1,

    /// <summary>Playing.</summary>
    Playing = 2,

    /// <summary>Paused.</summary>
    Paused = 3,
}

/// <summary>How a 3D sound's volume falls with its distance from the listener.</summary>
public enum Rolloff : uint
{
    /// <summary>The minimum distance over the distance: loud near and falling fast, then slowly, held at what it is at the maximum distance beyond it.</summary>
    Logarithmic = 0,

    /// <summary>Straight from the whole of it at the minimum distance to nothing at the maximum.</summary>
    Linear = 1,
}

/// <summary>How a clip is kept once it is loaded: what its import settings call its Load Type.</summary>
public enum AudioLoadType : uint
{
    /// <summary>Decoded whole as it loads, so it plays at once and as often as asked, at the most memory.</summary>
    DecompressOnLoad = 0,

    /// <summary>Kept as the file's bytes and decoded as each sound of it plays: less memory, more work.</summary>
    CompressedInMemory = 1,

    /// <summary>Read from its file or its pack as each sound of it plays, and kept nowhere: for music and what else is long.</summary>
    Streaming = 2,
}

/// <summary>What a clip's import settings say of it as it is played.</summary>
/// <remarks>Laid out as <c>abyss_core::audio::AudioSettings</c> is, 16 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct AudioSettings
{
    /// <summary>The settings of a clip nothing says anything of: decoded whole as it loads.</summary>
    public static AudioSettings Default => default;

    /// <summary>How it is kept once loaded.</summary>
    public AudioLoadType LoadType { get; init; }

    private readonly uint _reserved0;
    private readonly uint _reserved1;
    private readonly uint _reserved2;
}

/// <summary>
/// How a sound is played: how loud and how high, whether it loops and fades in, and, played in the
/// world, how it falls off with its distance from the listener.
/// </summary>
public readonly record struct PlayOptions()
{
    /// <summary>How loud, from 0, silent, to 1, the clip as it is.</summary>
    public float Volume { get; init; } = 1f;

    /// <summary>How fast, and so how high: 1 is the clip as it is, 2 an octave up and twice as fast.</summary>
    public float Pitch { get; init; } = 1f;

    /// <summary>Where between the speakers, from -1, the left, to 1, the right.</summary>
    public float Pan { get; init; }

    /// <summary>Whether it plays again from the start each time it ends, until it is stopped.</summary>
    public bool Loop { get; init; }

    /// <summary>How many seconds it takes to come up from silence.</summary>
    public float FadeIn { get; init; }

    /// <summary>Played in the world, how much of a 3D sound it is: 0 heard as a 2D sound is, 1 panned and fallen off by where it is.</summary>
    public float SpatialBlend { get; init; } = 1f;

    /// <summary>Played in the world, how near it is heard at its whole volume.</summary>
    public float MinDistance { get; init; } = 1f;

    /// <summary>Played in the world, how far its volume falls to what it ends at.</summary>
    public float MaxDistance { get; init; } = 500f;

    /// <summary>Played in the world, how its volume falls between the two.</summary>
    public Rolloff Rolloff { get; init; }

    /// <summary>How many seconds into its clip it starts.</summary>
    public float Start { get; init; }

    /// <summary>
    /// The bus of the game's mix it plays on, by its name as the Audio tab shows it: <c>"SFX"</c>.
    /// Null for Master; a bus the mix has not plays it on Master, and the log says so.
    /// </summary>
    public string? Bus { get; init; }

    /// <summary>The options as the engine reads them, played on <paramref name="bus"/>, by its identity.</summary>
    internal NativePlayOptions Native(ulong bus = AudioMix.Master) => new()
    {
        Volume = Volume,
        Pitch = Pitch,
        Pan = Pan,
        FadeIn = FadeIn,
        SpatialBlend = SpatialBlend,
        MinDistance = MinDistance,
        MaxDistance = MaxDistance,
        Rolloff = (uint)Rolloff,
        Looped = Loop ? 1u : 0u,
        Start = Start,
        Bus = bus,
    };
}

/// <summary>
/// A volume as a share of the whole and as decibels, turned into each other: a bus's fader is in
/// decibels, a sound's volume and a meter's level a share from zero to one.
/// </summary>
/// <remarks>
/// A half is about -6 decibels and a tenth -20: twenty times the share's logarithm. The quietest a
/// fader goes, <see cref="AudioMix.LeastVolume"/>, stands for silence both ways, so a slider's zero
/// can be given to a bus as it is.
/// </remarks>
public static class Decibels
{
    /// <summary>A share of the whole in decibels: one is zero, a half about -6; zero, or less, the quietest a fader goes.</summary>
    public static float FromLinear(float linear) =>
        linear > 0f ? MathF.Max(20f * MathF.Log10(linear), AudioMix.LeastVolume) : AudioMix.LeastVolume;

    /// <summary>Decibels as a share of the whole: zero is one, -6 about a half; the quietest a fader goes, or less, zero.</summary>
    public static float ToLinear(float decibels) =>
        decibels > AudioMix.LeastVolume ? MathF.Pow(10f, decibels / 20f) : 0f;
}

/// <summary>How loud a bus of the mix has been since it was last asked: what the Audio tab's meters show.</summary>
/// <param name="Bus">The bus, by its identity.</param>
/// <param name="Left">The loudest sample of its left channel as it leaves its fader, from zero; one is full scale.</param>
/// <param name="Right">Its right channel's.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct BusLevel(ulong Bus, float Left, float Right);

/// <summary>Laid out as <c>AbyssAudioClipInfo</c> is, 16 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativeClipInfo
{
    public double Duration;
    public uint Kept;
    public uint Landed;
}

/// <summary>Laid out as <c>AbyssPlayOptions</c> is, 48 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativePlayOptions
{
    public float Volume;
    public float Pitch;
    public float Pan;
    public float FadeIn;
    public float SpatialBlend;
    public float MinDistance;
    public float MaxDistance;
    public uint Rolloff;
    public uint Looped;
    public float Start;
    public ulong Bus;
}

/// <summary>
/// Sound as a game plays it from code: a clip played as a 2D sound, at a point in the world or on an
/// entity, and each sound stopped, paused, resumed or changed. What <see cref="World.Audio"/> returns.
/// </summary>
/// <remarks>
/// <para>
/// A sound gets its <see cref="Sound"/> at once and starts on the next frame after its clip has
/// loaded; sounds requested in the same frame start together.
/// </para>
/// <para>
/// A 3D sound pans by its side of the listener and falls off with distance by
/// <see cref="PlayOptions.Rolloff"/> between <see cref="PlayOptions.MinDistance"/> and
/// <see cref="PlayOptions.MaxDistance"/>, as much as <see cref="PlayOptions.SpatialBlend"/> says. It is
/// heard from the first entity with an <c>AudioListener</c>, else from the game's first camera.
/// </para>
/// <para>
/// An entity's <c>AudioSource</c> plays its clip on the entity when play starts if it plays on awake,
/// and whenever <see cref="Play(ulong)"/> asks, following its settings as they change. Every sound plays
/// on a bus of the game's mix (<see cref="AudioMix"/>): Master, or the one its options or its Audio
/// Source's Output name. Code can change a bus's volume and mute it by name until play ends. In the
/// editor, sounds pause while play is paused and stop when it stops.
/// </para>
/// </remarks>
/// <param name="world">The world it plays in.</param>
public readonly unsafe struct WorldAudio(World world)
{
    private const uint Nowhere = 0;
    private const uint At = 1;
    private const uint On = 2;

    /// <summary>Plays a clip as a 2D sound, heard the same wherever the listener is.</summary>
    /// <exception cref="AbyssException">The id names no clip, or the world has no sound.</exception>
    public Sound Play(AudioClipId clip, PlayOptions? options = null) => Played(clip, Nowhere, null, 0, options);

    /// <summary>Plays a clip at a point in the world.</summary>
    /// <exception cref="AbyssException">The id names no clip, or the world has no sound.</exception>
    public Sound PlayAt(AudioClipId clip, Vector3 position, PlayOptions? options = null)
    {
        float* at = stackalloc float[3] { position.X, position.Y, position.Z };
        return Played(clip, At, at, 0, options);
    }

    /// <summary>Plays a clip on an entity, following it as it moves and stopping if it goes.</summary>
    /// <exception cref="AbyssException">The id names no clip, the entity does not exist, or the world has no sound.</exception>
    public Sound PlayOn(ulong entity, AudioClipId clip, PlayOptions? options = null) => Played(clip, On, null, entity, options);

    /// <summary>
    /// Plays the <c>AudioSource</c> on an entity, as it says, stopping what it played before; the sound
    /// it will be, which <see cref="SoundOf"/> gives too.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no sound.</exception>
    public Sound Play(ulong entity)
    {
        ulong sound;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_play_source(world.CheckedHandle, entity, &sound));
        }

        return new Sound(sound);
    }

    /// <summary>The sound the <c>AudioSource</c> on an entity plays, or played last; none for one that has played none.</summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public Sound SoundOf(ulong entity)
    {
        ulong sound;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_sound_of(world.CheckedHandle, entity, &sound));
        }

        return new Sound(sound);
    }

    /// <summary>Mutes every sound the game plays, which go on silent, or lifts the mute: the editor's Mute Audio.</summary>
    public void SetMuted(bool muted)
    {
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_mute(world.CheckedHandle, muted ? 1u : 0u));
        }
    }

    /// <summary>Whether every sound the game plays is muted; see <see cref="SetMuted"/>. Never in a world with no sound.</summary>
    public bool IsMuted
    {
        get
        {
            uint muted;
            lock (world.AudioLock)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_audio_muted(world.CheckedHandle, &muted));
            }

            return muted != 0;
        }
    }

    /// <summary>Whether the game's mix has a bus called <paramref name="name"/>, as it is written.</summary>
    public bool HasBus(string name) => BusNamed(name) is not null;

    /// <summary>
    /// Turns the bus called <paramref name="bus"/> to <paramref name="decibels"/>, held from -80 to
    /// +6 so minus infinity silences it, until play ends; a bus the mix has not is said in the log,
    /// and a volume that is no number changes nothing.
    /// </summary>
    public void SetBusVolume(string bus, float decibels) => ChangeBus(bus, AbyssFfi.BusVolume, decibels);

    /// <summary>
    /// Turns the bus called <paramref name="bus"/> to <paramref name="linear"/>, a share of the whole
    /// from 0, silent, to 1, its fader at zero decibels, until play ends: what a settings menu's
    /// slider gives; see <see cref="Decibels.FromLinear"/>.
    /// </summary>
    public void SetBusVolumeLinear(string bus, float linear) => SetBusVolume(bus, Decibels.FromLinear(linear));

    /// <summary>Mutes the bus called <paramref name="bus"/>, or lifts its mute, until play ends; a bus the mix has not is said in the log.</summary>
    public void SetBusMute(string bus, bool muted) => ChangeBus(bus, AbyssFfi.BusMute, muted ? 1f : 0f);

    /// <summary>
    /// Bypasses the effects of the bus called <paramref name="bus"/>, each turned dry, or lifts it,
    /// until play ends: what its B button does. A bus the mix has not is said in the log.
    /// </summary>
    public void SetBusBypass(string bus, bool bypassed) => ChangeBus(bus, AbyssFfi.BusBypass, bypassed ? 1f : 0f);

    /// <summary>
    /// Ticks the effect <paramref name="index"/> of the bus called <paramref name="bus"/> on or off,
    /// the top one 0, until play ends; one off is turned dry. A bus or an effect there is not is said
    /// in the log.
    /// </summary>
    public void SetBusEffectEnabled(string bus, int index, bool on) => ChangeEffect(bus, index, AbyssFfi.EffectOn, on ? 1f : 0f, 0f);

    /// <summary>
    /// Turns the setting <paramref name="value"/> of the effect <paramref name="index"/> of the bus
    /// called <paramref name="bus"/>, the top one 0, to <paramref name="amount"/>, in the setting's
    /// own unit and kept to its range, over <paramref name="fade"/> seconds, until play ends: a Low
    /// Pass's cutoff lowered as the camera goes under water.
    /// </summary>
    /// <remarks>
    /// A bus or an effect there is not, a setting its kind has not, and a Delay's
    /// <see cref="BusEffectValue.Time"/>, which is set as the bus's tracks are made, change nothing,
    /// and the log says so.
    /// </remarks>
    public void SetBusEffect(string bus, int index, BusEffectValue value, float amount, float fade = 0f) =>
        ChangeEffect(bus, index, (uint)value, amount, fade);

    /// <summary>
    /// How loud each bus has been since this was last asked, in the mix's order: the loudest sample
    /// of each channel as it leaves its fader. Empty in a world with no sound.
    /// </summary>
    public IReadOnlyList<BusLevel> BusLevels()
    {
        Span<BusLevel> levels = stackalloc BusLevel[32];
        uint count;
        lock (world.AudioLock)
        {
            fixed (BusLevel* into = levels)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_audio_bus_levels(world.CheckedHandle, into, (uint)levels.Length, &count));
            }

            if (count > levels.Length)
            {
                var all = new BusLevel[count];
                fixed (BusLevel* into = all)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_audio_bus_levels(world.CheckedHandle, into, count, &count));
                }

                return all[..(int)Math.Min(count, (uint)all.Length)];
            }
        }

        return levels[..(int)count].ToArray();
    }

    /// <summary>Stops a sound, fading it out over <paramref name="fadeOut"/> seconds. One that is over is asked nothing.</summary>
    public void Stop(Sound sound, float fadeOut = 0f) => Control(sound, AbyssFfi.AudioStop, 0f, fadeOut);

    /// <summary>Pauses a sound, fading it out over <paramref name="fadeOut"/> seconds.</summary>
    public void Pause(Sound sound, float fadeOut = 0f) => Control(sound, AbyssFfi.AudioPause, 0f, fadeOut);

    /// <summary>Resumes a paused sound, fading it in over <paramref name="fadeIn"/> seconds.</summary>
    public void Resume(Sound sound, float fadeIn = 0f) => Control(sound, AbyssFfi.AudioResume, 0f, fadeIn);

    /// <summary>Makes a sound this loud, from 0 to 1, over <paramref name="fade"/> seconds.</summary>
    public void SetVolume(Sound sound, float volume, float fade = 0f) => Control(sound, AbyssFfi.AudioVolume, volume, fade);

    /// <summary>Makes a sound this fast and high, 1 as its clip is, over <paramref name="fade"/> seconds.</summary>
    public void SetPitch(Sound sound, float pitch, float fade = 0f) => Control(sound, AbyssFfi.AudioPitch, pitch, fade);

    /// <summary>Has a sound loop from now on, or end where its clip does.</summary>
    public void SetLooping(Sound sound, bool looping) => Control(sound, AbyssFfi.AudioLoop, looping ? 1f : 0f, 0f);

    /// <summary>How many seconds into its clip a sound is, playing or paused; zero for one that has not started or is over.</summary>
    public double PositionOf(Sound sound)
    {
        double seconds;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_position(world.CheckedHandle, sound.Id, &seconds));
        }

        return seconds;
    }

    /// <summary>How far along a sound is.</summary>
    public SoundState StateOf(Sound sound)
    {
        uint state;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_sound_state(world.CheckedHandle, sound.Id, &state));
        }

        return (SoundState)state;
    }

    /// <summary>Whether a sound is playing, or waiting for its clip to start.</summary>
    public bool IsPlaying(Sound sound) => StateOf(sound) is SoundState.Playing or SoundState.Waiting;

    /// <summary>How a sound is played as the engine takes it: <paramref name="options"/>, or the defaults, its bus by its identity.</summary>
    internal NativePlayOptions NativeOf(PlayOptions? options)
    {
        PlayOptions asked = options ?? new PlayOptions();
        return asked.Native(asked.Bus is { } name ? BusOrMaster(name) : AudioMix.Master);
    }

    private Sound Played(AudioClipId clip, uint place, float* position, ulong entity, PlayOptions? options)
    {
        NativePlayOptions given = NativeOf(options);
        ulong sound;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_play(world.CheckedHandle, clip.Value, place, position, entity, &given, &sound));
        }

        return new Sound(sound);
    }

    /// <summary>The bus called <paramref name="name"/>, by its identity, or null.</summary>
    private ulong? BusNamed(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        ulong bus;
        uint found;
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_bus_named(world.CheckedHandle, name, &bus, &found));
        }

        return found != 0 ? bus : null;
    }

    private ulong BusOrMaster(string name)
    {
        if (BusNamed(name) is { } bus)
        {
            return bus;
        }

        Log.Warning($"The mix has no bus called {name}, so the sound plays on Master");
        return AudioMix.Master;
    }

    private void ChangeEffect(string name, int index, uint value, float amount, float fade)
    {
        if (BusNamed(name) is not { } bus)
        {
            Log.Warning($"The mix has no bus called {name}, so nothing changed");
            return;
        }

        if (index < 0)
        {
            Log.Warning($"{name} has no effect {index}, so nothing changed");
            return;
        }

        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_change_bus_effect(world.CheckedHandle, bus, (uint)index, value, amount, fade));
        }
    }

    private void ChangeBus(string name, uint change, float value)
    {
        if (BusNamed(name) is not { } bus)
        {
            Log.Warning($"The mix has no bus called {name}, so nothing changed");
            return;
        }

        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_change_bus(world.CheckedHandle, bus, change, value));
        }
    }

    private void Control(Sound sound, uint control, float value, float fade)
    {
        lock (world.AudioLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_control(world.CheckedHandle, sound.Id, control, value, fade));
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>What calls about sound take turns on, as a game's systems running together ask.</summary>
    internal readonly object AudioLock = new();

    /// <summary>Sound, as a game plays it from its code; see <see cref="WorldAudio"/>.</summary>
    public WorldAudio Audio => new(this);

    /// <summary>
    /// Starts loading the sound clip at <paramref name="path"/> and returns the id it will be known by:
    /// read off the frame, kept as its import settings say, and played as soon as it is asked, starting
    /// once it has landed.
    /// </summary>
    /// <remarks>
    /// The same path again is the same id, held once more; each load is let go of with
    /// <see cref="Release(AudioClipId)"/>. <see cref="StateOf(AudioClipId)"/> says whether it has
    /// landed, and failed for a file that is not there or is no sound, which the log says.
    /// </remarks>
    /// <param name="path">The clip's path under the asset root: <c>audio/hit.wav</c>.</param>
    /// <exception cref="AbyssException">Assets are not enabled, or the path leaves the asset root.</exception>
    public AudioClipId LoadAudioClip(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_audio_load(_handle, path, &id));
        }

        return new AudioClipId(id);
    }

    /// <summary>
    /// Starts loading the sound in <paramref name="file"/>, a file anywhere and no asset of the game's,
    /// and returns a new id for it: a sound the editor plays, as one of a store's it fetched.
    /// </summary>
    /// <remarks>
    /// It is streamed from the file as it plays, so the file must stay until the clip is let go of with
    /// <see cref="Release(AudioClipId)"/>. Each call is a load of its own. <see cref="StateOf(AudioClipId)"/>
    /// says failed for a file that is not there or is no sound, which the log says.
    /// </remarks>
    /// <param name="file">The file's whole path: a WAV, OGG Vorbis, MP3 or FLAC.</param>
    /// <exception cref="AbyssException">Assets are not enabled, or in a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal AudioClipId LoadAudioFile(string file)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(file);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_audio_load_file(_handle, Path.GetFullPath(file), &id));
        }

        return new AudioClipId(id);
    }

    /// <summary>Starts loading a sound clip by its key - <c>Addresses.Audio.Hit</c> - found by its identity wherever it is, then by its address.</summary>
    /// <param name="clip">The key the build wrote for an addressable sound.</param>
    public AudioClipId LoadAudioClip(AudioAddress clip) => LoadAudioClip(PathOf(clip));

    /// <summary>Starts loading the sound clip a component names, found by its identity wherever it is. See <see cref="LoadAudioClip(string)"/>.</summary>
    /// <param name="clip">What the component holds: a sound clip's identity.</param>
    /// <exception cref="ArgumentException">It names no clip.</exception>
    public AudioClipId LoadAudioClip(AudioClipRef clip)
    {
        if (clip.IsNone)
        {
            throw new ArgumentException("the reference names no sound clip: nothing was put in its slot", nameof(clip));
        }

        return LoadAudioClip(AudioAddress.FromId(clip.Id));
    }

    /// <summary>How far along a clip's load is.</summary>
    public AssetState StateOf(AudioClipId clip) => StateOf(clip.Value);

    /// <summary>
    /// How long a clip plays, at its own pitch, and how it is kept, once it has landed; null while it
    /// is on its way, and a kept load type of null for a clip that could not be read.
    /// </summary>
    /// <exception cref="AbyssException">The id names no clip.</exception>
    public (TimeSpan Duration, AudioLoadType? Kept)? InfoOf(AudioClipId clip)
    {
        ThrowIfDisposed();

        NativeClipInfo info;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_audio_clip_info(_handle, clip.Value, &info));
        }

        if (info.Landed == 0)
        {
            return null;
        }

        return (TimeSpan.FromSeconds(info.Duration), info.Kept == uint.MaxValue ? null : (AudioLoadType)info.Kept);
    }

    /// <summary>What a clip was loaded by: its path.</summary>
    /// <exception cref="AbyssException">The world never gave out that id, or it has gone.</exception>
    public string PathOf(AudioClipId clip) => PathOf(clip.Value);

    /// <summary>Lets go of one load of a clip; what plays it plays it on, and it goes once nothing holds it.</summary>
    public void Release(AudioClipId clip) => Release(clip.Value);

    /// <summary>
    /// Plays the game's mix from the next frame, dropping what code changed in the previous one: what the
    /// editor sends as the Audio tab changes, and a game as it starts. A world with no sound plays none.
    /// </summary>
    /// <exception cref="AbyssException">The engine cannot use the mix, saying why.</exception>
    public void UseAudioMix(AudioMix mix)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(mix);

        lock (AudioLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_audio_use_mix(_handle, mix.ToJson()));
        }
    }

    /// <summary>
    /// Says what the project's clip at <paramref name="path"/> is played with, as its import settings
    /// say: what the editor tells the world it plays a project in. A clip loaded already is read again
    /// with them. A clip in a pack is played with the settings it was packed with.
    /// </summary>
    /// <exception cref="AbyssException">The path leaves the asset root, or the settings say what the engine does not have.</exception>
    public void UseAudioSettings(string path, AudioSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_use_settings(_handle, path, &settings));
        }
    }
}
