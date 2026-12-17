using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary><see cref="abyss_audio_control"/>: stop, fading out.</summary>
    public const uint AudioStop = 0;

    /// <summary><see cref="abyss_audio_control"/>: pause, fading out.</summary>
    public const uint AudioPause = 1;

    /// <summary><see cref="abyss_audio_control"/>: resume, fading in.</summary>
    public const uint AudioResume = 2;

    /// <summary><see cref="abyss_audio_control"/>: be so loud.</summary>
    public const uint AudioVolume = 3;

    /// <summary><see cref="abyss_audio_control"/>: be so fast and high.</summary>
    public const uint AudioPitch = 4;

    /// <summary><see cref="abyss_audio_control"/>: loop from now on for a value that is not zero, or end where its clip does.</summary>
    public const uint AudioLoop = 5;

    /// <summary><c>abyss_audio_change_bus</c>'s change: be <c>value</c> decibels.</summary>
    public const uint BusVolume = 0;

    /// <summary><c>abyss_audio_change_bus</c>'s change: be muted for a <c>value</c> that is not zero.</summary>
    public const uint BusMute = 1;

    /// <summary><c>abyss_audio_change_bus</c>'s change: have its effects bypassed for a <c>value</c> that is not zero.</summary>
    public const uint BusBypass = 2;

    /// <summary><c>abyss_audio_change_bus_effect</c>'s value that ticks the effect on, for an amount that is not zero, or off.</summary>
    public const uint EffectOn = uint.MaxValue;

    /// <summary>Starts loading a sound clip and returns the id it will be known by.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_load(nint world, string path, ulong* outClip);

    /// <summary>Starts loading the sound in a file anywhere, for the editor alone, and returns a new id for it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_load_file(nint world, string path, ulong* outClip);

    /// <summary>Says what the project's clip at <c>path</c> is played with: an <c>Abyss.Core.AudioSettings</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_settings(nint world, string path, void* settings);

    /// <summary>
    /// Asks for a clip to be played nowhere (0), at <c>position</c> (1) or on <c>entity</c> (2), with
    /// options laid out as <c>AbyssPlayOptions</c>, or the default ones for null; writes the sound.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_play(
        nint world,
        ulong clip,
        uint place,
        float* position,
        ulong entity,
        void* options,
        ulong* outSound);

    /// <summary>Asks a sound to stop, pause, resume or change, as <c>control</c> says, over <c>fade</c> seconds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_control(nint world, ulong sound, uint control, float value, float fade);

    /// <summary>Writes how long a clip plays and how it is kept, once it has landed: 16 bytes, a <c>double</c> then two <c>uint</c>s.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_clip_info(nint world, ulong clip, void* outInfo);

    /// <summary>Asks the Audio Source on <c>entity</c> to play, what it played stopped, and writes the sound it will be.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_play_source(nint world, ulong entity, ulong* outSound);

    /// <summary>Writes the sound the Audio Source on <c>entity</c> plays, or played last: zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_sound_of(nint world, ulong entity, ulong* outSound);

    /// <summary>Mutes every sound a game plays, for a <c>muted</c> that is not zero, or lifts the mute.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_mute(nint world, uint muted);

    /// <summary>Writes whether every sound a game plays is muted: one for muted, zero for not.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_muted(nint world, uint* outMuted);

    /// <summary>Writes how many seconds into its clip a sound is: zero for one that has not started or is over.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_position(nint world, ulong sound, double* outSeconds);

    /// <summary>Plays the project's mix from the next frame: the text of <c>settings/audio.json</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_mix(nint world, string json);

    /// <summary>Writes the identity of the mix's bus called <c>name</c>, and one to <c>outFound</c> where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_bus_named(nint world, string name, ulong* outBus, uint* outFound);

    /// <summary>Asks a bus to change until play ends, as <c>change</c> says: <see cref="BusVolume"/> or <see cref="BusMute"/>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_change_bus(nint world, ulong bus, uint change, float value);

    /// <summary>
    /// Asks a bus's effect <c>index</c> to change until play ends: its setting <c>value</c> to
    /// <c>amount</c> over <c>fade</c> seconds, or, for <see cref="EffectOn"/>, ticked on or off.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_change_bus_effect(nint world, ulong bus, uint index, uint value, float amount, float fade);

    /// <summary>Writes every kind of bus effect and its settings, as JSON. No world; any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_effects(byte* output, uint capacity, uint* written);

    /// <summary>
    /// Writes each bus's loudest sample of each channel since this was last asked, sixteen bytes a
    /// bus - its identity, then its left and its right - as many as <c>capacity</c> holds, and how
    /// many buses there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_bus_levels(nint world, void* outLevels, uint capacity, uint* outCount);

    /// <summary>
    /// Reads the sound file <c>file</c> whole and writes what it holds - twenty-four bytes laid out as
    /// <c>AudioShape</c> - and its waveform, <c>columns</c> wide: each channel's lowest and highest
    /// sample of each column, two floats a column. No world; any thread.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_peaks(string file, uint columns, float* outPeaks, uint capacity, void* outShape);

    /// <summary>Writes the sound clip importer's version: a cache holding a clip imported by any other imports it again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_importer_version(uint* outVersion);

    /// <summary>
    /// Imports the sound file <c>source</c> as <c>settings</c> say - sixteen bytes laid out as
    /// <c>AudioImportSettings</c> - into <c>artifact</c>, and writes what it made, thirty-two bytes. No world; any thread.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_import(string source, void* settings, string artifact, void* outMade);

    /// <summary>Says the project's clip at <c>path</c> is read from its import at <c>artifact</c>, or from its file again for null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_imported(nint world, string path, string? artifact);

    /// <summary>Writes how far along a sound is: stopped, waiting, playing or paused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_sound_state(nint world, ulong sound, uint* outState);
}
