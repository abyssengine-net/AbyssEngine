using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// Sound from C#: a clip loaded from the project's folder or a pack, played as a 2D sound, at a
/// point and on an entity, and asked to stop, pause, resume and change; the rows laid out as the
/// engine's, and what cannot be played refused with why.
/// </summary>
public sealed class AudioTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-audio-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AudioTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "audio"));
        File.WriteAllBytes(Path.Combine(_root, "audio", "beep.wav"), Wav(0.25f));
        File.WriteAllBytes(Path.Combine(_root, "audio", "long.wav"), Wav(3f));
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A WAV of <paramref name="seconds"/> of a tone, one channel of 16 bits at 8,000 a second.</summary>
    internal static byte[] Wav(float seconds)
    {
        const int Rate = 8_000;
        int samples = (int)(seconds * Rate);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (int at = 0; at < samples; at++)
        {
            writer.Write((short)(Math.Sin(at * 440.0 * 2 * Math.PI / Rate) * 8_000));
        }

        writer.Flush();
        return stream.ToArray();
    }

    private World Ready(string? assets = null)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets ?? _root) });
        _worlds.Add(world);
        return world;
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    private static AudioClipId Loaded(World world, string path)
    {
        AudioClipId clip = world.LoadAudioClip(path);
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        return clip;
    }

    /// <summary>The rows are as big as the engine's, and a sound clip's id reads as one.</summary>
    [Fact]
    public void TheRowsAreTheEnginesSize()
    {
        Assert.Equal(16, Unsafe.SizeOf<AudioSettings>());
        Assert.Equal(48, Unsafe.SizeOf<NativePlayOptions>());
        Assert.Equal(16, Unsafe.SizeOf<BusLevel>());
        Assert.Equal(8, Unsafe.SizeOf<Sound>());
        Assert.Equal(32, Unsafe.SizeOf<ImportedAudio>());
        Assert.Equal(24, Unsafe.SizeOf<AudioShape>());
        Assert.Equal(16, Unsafe.SizeOf<NativeAudioImportSettings>());
        Assert.Equal("sound clip 3", Assets.Describe((8UL << 56) | 3));
    }

    /// <summary>A sound's options start as the engine's own: whole, at its pitch, centered, once, from its start, and fully 3D from 1 to 500 by a logarithmic rolloff.</summary>
    [Fact]
    public void PlayOptionsStartAsTheEnginesDo()
    {
        NativePlayOptions native = new PlayOptions().Native();
        Assert.Equal((1f, 1f, 0f, 0f), (native.Volume, native.Pitch, native.Pan, native.FadeIn));
        Assert.Equal((1f, 1f, 500f), (native.SpatialBlend, native.MinDistance, native.MaxDistance));
        Assert.Equal((0u, 0u, 0f), (native.Rolloff, native.Looped, native.Start));
        Assert.Equal((AudioMix.Master, (string?)null), (native.Bus, new PlayOptions().Bus));
        Assert.Equal(7UL, new PlayOptions { Bus = "SFX" }.Native(7).Bus);

        NativePlayOptions given = new PlayOptions { Loop = true, Rolloff = Rolloff.Linear, Volume = 0.5f, Start = 1.5f }.Native();
        Assert.Equal((1u, 1u, 0.5f, 1.5f), (given.Looped, given.Rolloff, given.Volume, given.Start));
    }

    /// <summary>
    /// A clip loaded from the project's folder lands, said by its path; a sound of it waits, plays,
    /// pauses, resumes and changes, and stops at once when asked; and the load let go of.
    /// </summary>
    [Fact]
    public void AClipIsLoadedAndASoundOfItPlayedPausedAndStopped()
    {
        World world = Ready();
        AudioClipId clip = Loaded(world, "audio/long.wav");
        Assert.Equal(AssetState.Loaded, world.StateOf(clip));
        Assert.Equal("audio/long.wav", world.PathOf(clip));
        (TimeSpan duration, AudioLoadType? kept) = world.InfoOf(clip)!.Value;
        Assert.Equal(3.0, duration.TotalSeconds, 3);
        Assert.Equal(AudioLoadType.DecompressOnLoad, kept);
        Assert.StartsWith("sound clip ", clip.ToString(), StringComparison.Ordinal);

        Sound sound = world.Audio.Play(clip);
        Assert.False(sound.IsNone);
        Assert.Equal(SoundState.Waiting, world.Audio.StateOf(sound));
        Assert.True(world.Audio.IsPlaying(sound));
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Playing);

        world.Audio.Pause(sound);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Paused);
        Assert.False(world.Audio.IsPlaying(sound));

        world.Audio.Resume(sound);
        world.Audio.SetVolume(sound, 0.25f, 0.5f);
        world.Audio.SetPitch(sound, 1.5f);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Playing);

        world.Audio.Stop(sound);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Stopped);
        world.Audio.Stop(sound);

        world.Release(clip);
    }

    /// <summary>A sound at a point and one on an entity play; one on an entity that is not there is refused.</summary>
    [Fact]
    public void ASoundIsPlayedAtAPointAndOnAnEntity()
    {
        World world = Ready();
        AudioClipId clip = Loaded(world, "audio/long.wav");
        CommandBuffer made = world.CreateCommandBuffer();
        SpawnBatch batch = made.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = 2f };
        ulong engine = batch.Entities[0];
        world.Apply(made);

        Sound at = world.Audio.PlayAt(clip, new Vector3(3f, 0f, 0f), new PlayOptions { MaxDistance = 40f });
        Sound on = world.Audio.PlayOn(engine, clip, new PlayOptions { Loop = true });
        Until(world, () => world.Audio.StateOf(at) == SoundState.Playing && world.Audio.StateOf(on) == SoundState.Playing);

        CommandBuffer gone = world.CreateCommandBuffer();
        gone.Despawn(engine);
        world.Apply(gone);
        Until(world, () => world.Audio.StateOf(on) == SoundState.Stopped);

        AbyssException missing = Assert.Throws<AbyssException>(() => world.Audio.PlayOn(engine, clip));
        Assert.Equal(AbyssStatus.EntityNotFound, missing.Status);
    }

    /// <summary>
    /// A clip's file says what it holds and its waveform: each column's lowest and highest sample, a
    /// tone's peaks its loudness; one that is no sound is refused.
    /// </summary>
    [Fact]
    public void AClipsFileSaysWhatItHoldsAndItsWaveform()
    {
        AudioPeaks peaks = AudioImporter.Peaks(Path.Combine(_root, "audio", "long.wav"), 64);
        Assert.Equal(new AudioShape(24_000, 8_000, 1, AudioCodec.Pcm, 0), peaks.Shape);
        Assert.Equal(TimeSpan.FromSeconds(3), peaks.Shape.Length);
        Assert.Equal((64, 128), (peaks.Columns, peaks.Values.Length));
        for (int column = 0; column < 64; column++)
        {
            (float low, float high) = peaks.At(0, column);
            Assert.InRange(low, -0.25f, -0.23f);
            Assert.InRange(high, 0.23f, 0.25f);
        }

        File.WriteAllText(Path.Combine(_root, "audio", "noise.wav"), "not a sound");
        Assert.Equal(AbyssStatus.InvalidAudio, Assert.Throws<AbyssException>(() => AudioImporter.Peaks(Path.Combine(_root, "audio", "noise.wav"), 8)).Status);
        Assert.Equal(TimeSpan.Zero, new AudioShape(10, 0, 1, AudioCodec.Other, 0).Length);
    }

    /// <summary>
    /// A sound starts as far into its clip as it is asked and says how far in it is; told to loop as
    /// it plays it goes round, and told not to, it ends.
    /// </summary>
    [Fact]
    public void ASoundStartsWhereAskedAndLoopsWhenTold()
    {
        World world = Ready();
        AudioClipId clip = Loaded(world, "audio/long.wav");
        Sound late = world.Audio.Play(clip, new PlayOptions { Start = 2f });
        Until(world, () => world.Audio.StateOf(late) == SoundState.Playing && world.Audio.PositionOf(late) > 0);
        Assert.InRange(world.Audio.PositionOf(late), 2.0, 2.9);
        world.Audio.Stop(late);
        Until(world, () => world.Audio.StateOf(late) == SoundState.Stopped);
        Assert.Equal(0.0, world.Audio.PositionOf(late));

        AudioClipId beep = Loaded(world, "audio/beep.wav");
        Sound sound = world.Audio.Play(beep);
        world.Audio.SetLooping(sound, true);
        DateTime past = DateTime.UtcNow.AddSeconds(0.6);
        Until(world, () => DateTime.UtcNow > past);
        Assert.Equal(SoundState.Playing, world.Audio.StateOf(sound));
        world.Audio.SetLooping(sound, false);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Stopped);
    }

    /// <summary>
    /// A clip is imported into the cache as its encoding says, and what was made said; a clip told its
    /// import is read from it in place of its file, and from its file again once told none; and a
    /// folder's run tells each imported clip whose import is in the cache, saying which have none.
    /// </summary>
    [Fact]
    public void AClipIsImportedAndPlayedFromItsImport()
    {
        string cache = Path.Combine(_root, "cache");
        string artifact = AudioImporter.ArtifactOf(cache, AssetGuid.Parse("2c41aaaaaaaaaaaaaaaaaaaaaaaaaaaa"), AudioCompression.Pcm);
        Assert.Equal(Path.Combine(cache, "audio", "2c", "2c41aaaaaaaaaaaaaaaaaaaaaaaaaaaa.wav"), artifact);
        Assert.EndsWith(".ogg", AudioImporter.ArtifactOf(cache, AssetGuid.Parse("2c41aaaaaaaaaaaaaaaaaaaaaaaaaaaa"), AudioCompression.Vorbis), StringComparison.Ordinal);

        var vorbis = AudioEncoding.Default with { Compression = AudioCompression.Vorbis };
        ImportedAudio made = AudioImporter.Import(Path.Combine(_root, "audio", "long.wav"), vorbis, artifact + ".ogg");
        Assert.Equal((24_000UL, 8_000u, 1u, 8_000u, 1u), (made.Frames, made.SampleRate, made.Channels, made.SourceRate, made.SourceChannels));
        Assert.Equal((ulong)new FileInfo(artifact + ".ogg").Length, made.Bytes);
        Assert.Equal(AbyssStatus.InvalidAudio, Assert.Throws<AbyssException>(() => AudioImporter.Import(Path.Combine(_root, "audio", "long.wav"), AudioEncoding.Default, artifact)).Status);
        Assert.True(AudioImporter.Version > 0);

        // The quarter-second clip's import, told as the long one's: the long clip plays a quarter second.
        AudioImporter.Import(Path.Combine(_root, "audio", "beep.wav"), AudioEncoding.Default with { Compression = AudioCompression.Pcm }, artifact);
        World world = Ready();
        AudioClipId clip = Loaded(world, "audio/long.wav");
        Assert.Equal(3.0, world.InfoOf(clip)!.Value.Duration.TotalSeconds, 3);
        world.UseImportedAudio("audio/long.wav", artifact);
        Until(world, () => world.InfoOf(clip) is { } info && Math.Abs(info.Duration.TotalSeconds - 0.25) < 1e-3);
        world.UseImportedAudio("audio/long.wav", null);
        Until(world, () => world.InfoOf(clip) is { } info && Math.Abs(info.Duration.TotalSeconds - 3.0) < 1e-3);

        // A folder's run: long.wav is PCM with the import in the cache, beep.wav Vorbis with none,
        // and quiet.wav As Encoded, which has none to have.
        File.WriteAllBytes(Path.Combine(_root, "audio", "quiet.wav"), Wav(0.1f));
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAudio("audio/long.wav", new AudioImport(AudioLoadType.DecompressOnLoad, AudioEncoding.Default with { Compression = AudioCompression.Pcm })));
        Assert.True(database.SetAudio("audio/beep.wav", new AudioImport(AudioLoadType.DecompressOnLoad, vorbis)));
        string placed = AudioImporter.ArtifactOf(cache, database.IdOf("audio/long.wav"), AudioCompression.Pcm);
        Directory.CreateDirectory(Path.GetDirectoryName(placed)!);
        File.Copy(artifact, placed);

        World played = Ready();
        IReadOnlyList<string> problems = AudioImporter.UseCache(played, database, cache);
        Assert.Contains(problems, problem => problem.StartsWith("audio/beep.wav has not been imported", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, problem => problem.Contains("long.wav", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, problem => problem.Contains("quiet.wav", StringComparison.Ordinal));
        AudioClipId imported = Loaded(played, "audio/long.wav");
        Assert.Equal(0.25, played.InfoOf(imported)!.Value.Duration.TotalSeconds, 3);
    }

    /// <summary>
    /// An Audio Source's clip is a sound clip it names: so the engine says of its field, which a scene
    /// writes as the file - <c>{"audio": path, "guid": ...}</c> - and reads back the same.
    /// </summary>
    [Fact]
    public void AnAudioSourcesClipIsWrittenAsTheFile()
    {
        World world = Ready();
        ComponentId source = world.LayoutOf("AudioSource").Id;
        FieldHint clip = Assert.Single(world.HintsOf(source), hint => hint.Asset != FieldAsset.None);
        Assert.Equal(("clip", FieldAsset.Audio), (clip.Field, clip.Asset));

        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("audio/long.wav");
        SceneLoad load = SceneFile.Apply(world, Sources(id), database);
        string json = SceneJson.ToJson(SceneFile.Capture(world, [.. load.Entities], database).Document);

        Assert.Contains("\"audio\": \"audio/long.wav\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{id}\"", json, StringComparison.Ordinal);
        SceneField field = SceneJson.Parse(json).Entities[0].Components.Single(component => component.Name == "AudioSource").Fields.Single(each => each.Name == "clip");
        Assert.Equal(new SceneReference(FieldAsset.Audio, "audio/long.wav", id), field.Reference);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        SceneFormatException wrong = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(json.Replace("\"audio/long.wav\"", "7", StringComparison.Ordinal)));
        Assert.Contains("names a sound clip by 7", wrong.Message, StringComparison.Ordinal);

        // An identity no file has now is found again by the path beside it, and still names a clip.
        SceneDocument lost = Sources(new AssetGuid(Guid.NewGuid()));
        lost.ResolveReferences(database);
        Assert.Equal(new SceneReference(FieldAsset.Audio, "audio/long.wav", id), lost.Entities[0].Components[1].Fields[0].Reference);
    }

    /// <summary>
    /// An Audio Source a scene names its clip in plays it on awake, found by its identity; one that
    /// does not play on awake plays when asked, which <see cref="WorldAudio.SoundOf"/> says too, and
    /// asked again stops what it played. Muted, the game's sounds go on.
    /// </summary>
    [Fact]
    public void AnAudioSourcePlaysTheClipItNames()
    {
        World world = Ready();
        AssetDatabase database = AssetDatabase.Open(_root);
        world.UseAssetIndex(database);
        SceneLoad load = SceneFile.Apply(world, Sources(database.IdOf("audio/long.wav")), database);
        (ulong awake, ulong asked) = (load.Entities[0], load.Entities[1]);

        Until(world, () => world.Audio.StateOf(world.Audio.SoundOf(awake)) == SoundState.Playing);
        Assert.Equal(Sound.None, world.Audio.SoundOf(asked));

        Sound first = world.Audio.Play(asked);
        Until(world, () => world.Audio.StateOf(first) == SoundState.Playing);
        Assert.Equal(first, world.Audio.SoundOf(asked));
        Sound second = world.Audio.Play(asked);
        Until(world, () => world.Audio.StateOf(second) == SoundState.Playing);
        Assert.Equal(SoundState.Stopped, world.Audio.StateOf(first));

        Assert.False(world.Audio.IsMuted);
        world.Audio.SetMuted(true);
        Assert.True(world.Audio.IsMuted);
        world.RunBevyFrame();
        Assert.Equal(SoundState.Playing, world.Audio.StateOf(second));
        world.Audio.SetMuted(false);
        Assert.False(world.Audio.IsMuted);

        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Audio.Play(0UL)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Audio.SoundOf(0UL)).Status);
    }

    /// <summary>Two Audio Sources naming the clip of <paramref name="clip"/>: one playing on awake, one not.</summary>
    private static SceneDocument Sources(AssetGuid clip)
    {
        var document = new SceneDocument();
        foreach ((string name, bool awake) in new[] { ("Awake", true), ("Asked", false) })
        {
            List<SceneField> fields = [SceneField.Referring("clip", FieldAsset.Audio, clip, "audio/long.wav")];
            if (!awake)
            {
                fields.Add(new SceneField("play_on_awake", [0]));
            }

            document.Entities.Add(new SceneEntity
            {
                Name = name,
                Components = [new SceneComponent { Name = "Transform", Fields = [] }, new SceneComponent { Name = "AudioSource", Fields = fields }],
            });
        }

        return document;
    }

    /// <summary>
    /// What cannot be played is refused with why: an id that names no clip, settings the engine does
    /// not have; and a file that is no sound fails, its sound given up.
    /// </summary>
    [Fact]
    public void WhatCannotBePlayedIsRefused()
    {
        World world = Ready();
        AbyssException unknown = Assert.Throws<AbyssException>(() => world.Audio.Play(new AudioClipId((8UL << 56) | 99)));
        Assert.Equal(AbyssStatus.AssetNotFound, unknown.Status);

        AbyssException settings = Assert.Throws<AbyssException>(
            () => world.UseAudioSettings("audio/beep.wav", new AudioSettings { LoadType = (AudioLoadType)9 }));
        Assert.Equal(AbyssStatus.InvalidAudio, settings.Status);

        File.WriteAllText(Path.Combine(_root, "audio", "noise.wav"), "not a sound");
        AudioClipId noise = Loaded(world, "audio/noise.wav");
        Assert.Equal(AssetState.Failed, world.StateOf(noise));
        Assert.Null(world.InfoOf(noise)!.Value.Kept);
        Sound sound = world.Audio.Play(noise);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Stopped);
    }

    /// <summary>
    /// A clip packed to be streamed is played from the pack by a world whose folder holds nothing,
    /// with the settings it was packed with; and one the editor says to stream from the folder is
    /// streamed from it.
    /// </summary>
    [Fact]
    public void AClipIsPlayedFromAPackOrStreamedFromItsFolder()
    {
        string pack = Path.Combine(_root, Pack.Main);
        using (PackWriter writer = PackWriter.Create(pack, AssetGuid.Parse("3c1a5e7f9b2d4c6e8f0a1b2c3d4e5f60")))
        {
            writer.AddAudio(
                AssetGuid.Parse("0a1b2c3d4e5f60718293a4b5c6d7e8f9"),
                "audio/theme.wav",
                new AudioSettings { LoadType = AudioLoadType.Streaming },
                Wav(2f));
            writer.Finish();
        }

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        World built = Ready(empty);
        built.MountPack(pack);
        AudioClipId theme = Loaded(built, "audio/theme.wav");
        Assert.Equal(AssetState.Loaded, built.StateOf(theme));
        Assert.Equal(AudioLoadType.Streaming, built.InfoOf(theme)!.Value.Kept);
        Assert.Equal(2.0, built.InfoOf(theme)!.Value.Duration.TotalSeconds, 3);
        Sound playing = built.Audio.Play(theme, new PlayOptions { Loop = true });
        Until(built, () => built.Audio.StateOf(playing) == SoundState.Playing);

        World editing = Ready();
        editing.UseAudioSettings("audio/long.wav", new AudioSettings { LoadType = AudioLoadType.Streaming });
        AudioClipId streamed = Loaded(editing, "audio/long.wav");
        Assert.Equal(AudioLoadType.Streaming, editing.InfoOf(streamed)!.Value.Kept);
        Sound sound = editing.Audio.Play(streamed);
        Until(editing, () => editing.Audio.StateOf(sound) == SoundState.Playing);
    }
}
