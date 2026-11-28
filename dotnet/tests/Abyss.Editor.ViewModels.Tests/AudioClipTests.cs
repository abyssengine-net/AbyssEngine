using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Sound clips in the editor: a file of the project's that is one, found by its kind; its inspector's
/// Load Type, written into its sidecar and played with by the world; every clip's told the world as
/// the project is scanned; and an addressable clip packed for a built game, which plays it.
/// </summary>
public sealed class AudioClipTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-audio-clips-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AudioClipTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "audio"));
        Directory.CreateDirectory(Path.Combine(_game, "assets", "scenes"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllBytes(Path.Combine(Assets, "audio", "theme.wav"), Wav(1f));
        File.WriteAllBytes(Path.Combine(Assets, "audio", "hit.wav"), Wav(0.25f));
    }

    private string Assets => Path.Combine(_game, "assets");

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

    /// <summary>A WAV of <paramref name="seconds"/> of noise, two channels of 16 bits at 48,000 a second: slow to encode well.</summary>
    private static byte[] LongWav(float seconds)
    {
        const int Rate = 48_000;
        int frames = (int)(seconds * Rate);
        var random = new Random(7);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (frames * 4));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(Rate);
        writer.Write(Rate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(frames * 4);
        for (int at = 0; at < frames * 2; at++)
        {
            writer.Write((short)random.Next(-8_000, 8_000));
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>The channels and the sample rate an Ogg Vorbis file says it holds, in its first header.</summary>
    private static (int Channels, int SampleRate) VorbisOf(string ogg)
    {
        byte[] bytes = File.ReadAllBytes(ogg);
        byte[] header = [1, .. "vorbis"u8];
        int at = bytes.AsSpan().IndexOf(header);
        Assert.True(at >= 0, "an Ogg Vorbis file");
        return (bytes[at + 11], BitConverter.ToInt32(bytes, at + 12));
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project(string? assets = null)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets ?? Assets) });
        _worlds.Add(world);
        return world;
    }

    private EditorViewModel Editor(World world)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return editor;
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

    private static void Landed(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Clips.Finish();
        editor.Variants.Finish();
        editor.Show();
    }

    private static AudioLoadType? Kept(World world, string path)
    {
        AudioClipId clip = world.LoadAudioClip(path);
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        return world.InfoOf(clip)?.Kept;
    }

    private static AudioClipViewModel Picked(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<AudioClipViewModel>(project.Inspected);
    }

    /// <summary>
    /// A WAV in the project is a sound clip: its kind, its search names and its words, loadable,
    /// addressable, and inspected as an audio clip.
    /// </summary>
    [Fact]
    public void AnAudioFileIsASoundClip()
    {
        EditorViewModel editor = Editor(Project());
        AudioClipViewModel inspected = Picked(editor, "audio/hit.wav");

        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.Path == "assets/audio/hit.wav");
        Assert.Equal(AssetFlavor.Audio, entry.Flavor);
        Assert.True(entry.IsAudio);
        Assert.True(entry.Loadable);
        Assert.Equal(["Audio", "AudioClip"], entry.Kinds);
        Assert.Equal(["audio/hit.wav", "audio/theme.wav"], editor.Project.AudioClips);

        Assert.Equal("Audio Clip", inspected.Kind);
        Assert.Equal("hit.wav", inspected.Name);
        Assert.NotNull(inspected.Address);
        Assert.NotEmpty(inspected.Identity);
        Assert.Equal(AudioLoadType.DecompressOnLoad, inspected.LoadType);
        Assert.Equal(
            ["Decompress On Load", "Compressed In Memory", "Streaming"],
            AudioClipViewModel.LoadTypes.Select(AudioClipViewModel.NameOf));

        editor.Project.Search = "t:audioclip hit";
        Assert.Equal(["assets/audio/hit.wav"], editor.Project.Contents.Select(each => each.Path));
        editor.Project.Search = "t:image";
        Assert.Empty(editor.Project.Contents);
    }

    /// <summary>
    /// A Load Type chosen is a change, which Revert puts back and Apply writes into the sidecar and
    /// has the world play the clip with.
    /// </summary>
    [Fact]
    public void ALoadTypeAppliedIsWrittenAndPlayedWith()
    {
        World world = Project();
        EditorViewModel editor = Editor(world);
        AudioClipViewModel inspected = Picked(editor, "audio/theme.wav");
        Assert.False(inspected.Changed);
        Assert.False(inspected.Apply.CanExecute(null));

        inspected.LoadType = AudioLoadType.CompressedInMemory;
        Assert.True(inspected.Changed);
        inspected.Revert.Execute(null);
        Assert.Equal(AudioLoadType.DecompressOnLoad, inspected.LoadType);
        Assert.False(inspected.Changed);

        inspected.LoadType = AudioLoadType.Streaming;
        Assert.True(inspected.Apply.CanExecute(null));
        inspected.Apply.Execute(null);
        Assert.False(inspected.Changed);
        Assert.Empty(inspected.Note);
        Assert.Equal(AudioLoadType.Streaming, AssetDatabase.Open(Assets).AudioOf("audio/theme.wav").LoadType);
        Assert.Equal(AudioLoadType.Streaming, Kept(world, "audio/theme.wav"));

        Assert.Equal(AudioLoadType.Streaming, Picked(editor, "audio/theme.wav").LoadType);
    }

    /// <summary>Every clip's Load Type, as its sidecar says, is told the world as the project is scanned.</summary>
    [Fact]
    public void EveryClipsLoadTypeIsToldTheWorldOnAScan()
    {
        Assert.True(AssetDatabase.Open(Assets).SetAudio("audio/hit.wav", new AudioImport(AudioLoadType.CompressedInMemory)));

        World world = Project();
        Editor(world);
        Assert.Equal(AudioLoadType.CompressedInMemory, Kept(world, "audio/hit.wav"));
        Assert.Equal(AudioLoadType.DecompressOnLoad, Kept(world, "audio/theme.wav"));
    }

    /// <summary>
    /// An addressable clip is packed as its file encodes it, with its Load Type, and a world with
    /// nothing but the pack plays it so; one nothing reaches is left out.
    /// </summary>
    [Fact]
    public void AnAddressableClipIsPackedAndPlayedFromThePack()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        Assert.True(database.SetAudio("audio/theme.wav", new AudioImport(AudioLoadType.Streaming)));
        Assert.True(database.SetAddress("audio/theme.wav", new AssetAddress("theme")));

        EditorViewModel editor = Editor(Project());
        string packed = Path.Combine(_game, "build", Pack.Main);
        Landed(editor);
        editor.Pack.Start(packed);
        Landed(editor);
        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));

        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Audio, pack.Find("audio/theme.wav").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("audio/hit.wav").Kind);
        }

        string empty = Path.Combine(_game, "player", "assets");
        Directory.CreateDirectory(empty);
        World player = Project(empty);
        player.MountPack(packed);
        Assert.Equal(AudioLoadType.Streaming, Kept(player, "audio/theme.wav"));
    }

    /// <summary>
    /// Settings applied while the clip's import is still under way are imported after it, never beside
    /// it, so the import left in the cache is the one they say: here one in stereo at the clip's own
    /// rate, after one mixed to mono and resampled to 8,000 a second, which takes far longer.
    /// </summary>
    [Fact]
    public void SettingsAppliedDuringAnImportAreImportedAfterIt()
    {
        const string song = "audio/song.wav";
        File.WriteAllBytes(Path.Combine(Assets, "audio", "song.wav"), LongWav(20f));
        World world = Project();
        EditorViewModel editor = Editor(world);
        AssetDatabase database = editor.Project.Database;

        editor.Clips.Applied(song, new AudioEncoding(AudioCompression.Vorbis, AudioEncoding.MostQuality, 8_000, true));
        Assert.True(editor.Clips.IsImporting(song));
        var quick = new AudioEncoding(AudioCompression.Vorbis, 10, 0, false);
        Assert.True(database.SetAudio(song, database.AudioOf(song) with { Encoding = quick }));
        editor.Clips.Applied(song, quick);
        Landed(editor);

        Assert.Equal((2, 48_000), VorbisOf(Assert.IsType<string>(editor.Clips.ArtifactOf(song))));
    }

    /// <summary>
    /// A Compression Format applied is written, and the clip imported into the cache in the
    /// background: importing until it lands, then its sizes said, and the world playing the import
    /// in place of its file, which it plays with its file gone. Opened again with its file written
    /// again unchanged, the import is kept as it was; set back to As Encoded, the world plays its
    /// file again.
    /// </summary>
    [Fact]
    public void AClipsCompressionAppliedIsImportedAndPlayedFromTheCache()
    {
        World world = Project();
        EditorViewModel editor = Editor(world);
        AudioClipViewModel inspected = Picked(editor, "audio/theme.wav");
        Assert.Equal("Original 15.7 KB, Imported 15.7 KB (100.0%)", inspected.Sizes);

        inspected.Compression = AudioCompression.Vorbis;
        inspected.Quality = 40;
        Assert.True(inspected.Changed);
        inspected.Apply.Execute(null);
        Assert.Empty(inspected.Note);
        Assert.True(inspected.Importing);
        Assert.Equal("Original 15.7 KB, importing", inspected.Sizes);
        Assert.Equal(new AudioEncoding(AudioCompression.Vorbis, 40, 0, false), AssetDatabase.Open(Assets).AudioOf("audio/theme.wav").Encoding);

        Landed(editor);
        Assert.False(inspected.Importing);
        CachedAudio held = Assert.IsType<CachedAudio>(editor.Clips.Imported("audio/theme.wav"));
        Assert.Equal((8_000u, 1u, 8_000UL), (held.Made.SampleRate, held.Made.Channels, held.Made.Frames));
        string artifact = Assert.IsType<string>(editor.Clips.ArtifactOf("audio/theme.wav"));
        Assert.EndsWith(".ogg", artifact, StringComparison.Ordinal);
        Assert.Matches(@"^Original 15\.7 KB, Imported \d+\.\d KB \(\d+\.\d%\)$", inspected.Sizes);
        Assert.True(File.Exists(Path.Combine(_game, "cache", AudioCache.ManifestName)));

        // Its load type changed, its encoding not: the import the cache holds is used, none made.
        AudioClipViewModel loaded = Picked(editor, "audio/theme.wav");
        loaded.LoadType = AudioLoadType.CompressedInMemory;
        loaded.Apply.Execute(null);
        Assert.False(loaded.Importing);
        Assert.Empty(loaded.Note);
        loaded.LoadType = AudioLoadType.DecompressOnLoad;
        loaded.Apply.Execute(null);

        // The world plays the import: with the file gone, the clip is there all the same.
        string source = Path.Combine(Assets, "audio", "theme.wav");
        byte[] bytes = File.ReadAllBytes(source);
        File.Delete(source);
        Assert.Equal(AudioLoadType.DecompressOnLoad, Kept(world, "audio/theme.wav"));

        // Opened again as it is: current at once, nothing imported.
        File.WriteAllBytes(source, bytes);
        File.SetLastWriteTimeUtc(source, held.Written);
        Assert.False(Editor(Project()).Clips.IsImporting("audio/theme.wav"));

        // Written again unchanged and opened again: imported again only as far as its hash.
        File.WriteAllBytes(source, bytes);
        DateTime made = File.GetLastWriteTimeUtc(artifact);
        EditorViewModel again = Editor(Project());
        Assert.True(again.Clips.IsImporting("audio/theme.wav"));
        Landed(again);
        Assert.Equal(made, File.GetLastWriteTimeUtc(artifact));
        Assert.Equal(held.Made, again.Clips.Imported("audio/theme.wav")?.Made);

        // Back to As Encoded: its file played again, which, gone, is no clip.
        AudioClipViewModel back = Picked(editor, "audio/theme.wav");
        Assert.Equal((AudioCompression.Vorbis, 40), (back.Compression, back.Quality));

        back.Compression = AudioCompression.AsEncoded;
        back.Apply.Execute(null);
        Assert.Empty(back.Note);
        Assert.Null(editor.Clips.ArtifactOf("audio/theme.wav"));
        Assert.Null(editor.Clips.Imported("audio/theme.wav"));
        Assert.Equal(AudioLoadType.DecompressOnLoad, Kept(world, "audio/theme.wav"));

        // Read again with its file gone, it is no clip: the world reads its file, not the import.
        File.Delete(source);
        world.UseAudioSettings("audio/theme.wav", new AudioSettings { LoadType = AudioLoadType.CompressedInMemory });
        Assert.Null(Kept(world, "audio/theme.wav"));
    }

    /// <summary>
    /// The controls say what they ask for: the lists by their names, a sample rate overridden starting
    /// at 22,050 Hz, a quality kept from 1 to 100, Revert putting all of it back; and As Encoded with
    /// mono asked for says only an import makes it, and imports nothing.
    /// </summary>
    [Fact]
    public void TheControlsSayWhatTheyAskFor()
    {
        EditorViewModel editor = Editor(Project());
        AudioClipViewModel inspected = Picked(editor, "audio/hit.wav");
        Assert.Equal(["As Encoded", "Vorbis", "ADPCM", "PCM"], AudioClipViewModel.Compressions.Select(AudioClipViewModel.NameOf));
        Assert.Equal(["Preserve Sample Rate", "Override Sample Rate"], AudioClipViewModel.RateSettings.Select(AudioClipViewModel.NameOfRateSetting));
        Assert.Equal([8_000, 11_025, 22_050, 32_000, 44_100, 48_000], AudioClipViewModel.SampleRates);
        Assert.Equal("22,050 Hz", AudioClipViewModel.NameOfRate(22_050));
        Assert.Equal((AudioCompression.AsEncoded, 70, false, false), (inspected.Compression, inspected.Quality, inspected.OverridesSampleRate, inspected.ForceToMono));

        inspected.OverridesSampleRate = true;
        Assert.Equal(22_050, inspected.SampleRate);
        Assert.Equal(22_050, inspected.Encoding.SampleRate);
        inspected.SampleRate = 11_025;
        inspected.ForceToMono = true;
        inspected.Quality = 500;
        Assert.Equal(100, inspected.Quality);
        inspected.Quality = -4;
        Assert.Equal(1, inspected.Quality);
        Assert.Equal(new AudioEncoding(AudioCompression.AsEncoded, 1, 11_025, true), inspected.Encoding);
        inspected.OverridesSampleRate = false;
        Assert.Equal(0, inspected.Encoding.SampleRate);

        inspected.Revert.Execute(null);
        Assert.Equal((70, false, false), (inspected.Quality, inspected.OverridesSampleRate, inspected.ForceToMono));
        Assert.False(inspected.Changed);

        inspected.ForceToMono = true;
        inspected.Apply.Execute(null);
        Assert.Equal("Resampling or mixing to mono re-encodes: pick a Compression Format.", inspected.Sizes);
        Assert.False(editor.Clips.IsImporting("audio/hit.wav"));
        Assert.True(AssetDatabase.Open(Assets).AudioOf("audio/hit.wav").Encoding.ForceToMono);

        // With no imports to ask, the sizes still follow what is applied.
        var alone = new AudioClipViewModel(AssetDatabase.Open(Assets), "assets/audio/theme.wav", "audio/theme.wav", null);
        Assert.StartsWith("Original 15.7 KB, Imported 15.7 KB", alone.Sizes, StringComparison.Ordinal);
        alone.SampleRate = 8_000;
        alone.OverridesSampleRate = true;
        alone.Apply.Execute(null);
        Assert.Equal("Resampling or mixing to mono re-encodes: pick a Compression Format.", alone.Sizes);
    }

    /// <summary>A clip that cannot be imported says why, and that it is not imported, its file played.</summary>
    [Fact]
    public void AClipThatCannotBeImportedSaysWhy()
    {
        File.WriteAllText(Path.Combine(Assets, "audio", "noise.wav"), "not a sound");
        EditorViewModel editor = Editor(Project());
        AudioClipViewModel inspected = Picked(editor, "audio/noise.wav");
        inspected.Compression = AudioCompression.Pcm;
        inspected.Apply.Execute(null);
        Landed(editor);

        Assert.Contains("it is no sound", inspected.Problem, StringComparison.Ordinal);
        Assert.EndsWith(", not imported yet", inspected.Sizes, StringComparison.Ordinal);
        Assert.Null(editor.Clips.ArtifactOf("audio/noise.wav"));
    }

    /// <summary>
    /// A clip imported as ADPCM is packed as its import, not its file, the build waiting for it to
    /// land; and a world with nothing but the pack plays it as long as it is.
    /// </summary>
    [Fact]
    public void AnImportedClipIsPackedAsItsImport()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        Assert.True(database.SetAudio("audio/theme.wav", new AudioImport(AudioLoadType.DecompressOnLoad, AudioEncoding.Default with { Compression = AudioCompression.Adpcm })));
        Assert.True(database.SetAddress("audio/theme.wav", new AssetAddress("theme")));

        EditorViewModel editor = Editor(Project());
        string packed = Path.Combine(_game, "build", Pack.Main);
        editor.Pack.Start(packed);
        editor.Pack.Pump();
        Assert.Equal("Building pack · waiting for imports", editor.Pack.Status);
        Landed(editor);
        Landed(editor);
        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));

        string artifact = Assert.IsType<string>(editor.Clips.ArtifactOf("audio/theme.wav"));
        using (Pack pack = Pack.Open(packed))
        {
            (PackEntryKind kind, long length) = pack.Find("audio/theme.wav");
            Assert.Equal((PackEntryKind.Audio, 16 + new FileInfo(artifact).Length), (kind, length));
            Assert.NotEqual(16 + new FileInfo(Path.Combine(Assets, "audio", "theme.wav")).Length, length);
        }

        string empty = Path.Combine(_game, "player", "assets");
        Directory.CreateDirectory(empty);
        World player = Project(empty);
        player.MountPack(packed);
        AudioClipId clip = player.LoadAudioClip("audio/theme.wav");
        Until(player, () => player.StateOf(clip) != AssetState.Loading);
        Assert.Equal(1.0, player.InfoOf(clip)!.Value.Duration.TotalSeconds, 6);
    }

    /// <summary>
    /// A clip's inspector lets it be heard: what its file holds read in the background, a sound of it
    /// played from where it is asked, its playhead moving, looped and stopped; imported, what is read
    /// is the import; and let go of, it stops.
    /// </summary>
    [Fact]
    public void AClipIsHeardInItsInspector()
    {
        World world = Project();
        EditorViewModel editor = Editor(world);
        AudioClipViewModel inspected = Picked(editor, "audio/theme.wav");
        SoundPreview sound = editor.Sounds;

        sound.Follow(inspected);
        Assert.Equal("audio/theme.wav", sound.Shown);
        sound.Finish();
        sound.Follow(inspected);
        Assert.Equal("PCM · 8,000 Hz · Mono · 0:01.000 · 15.7 KB", sound.Info);
        Assert.Equal(1.0, sound.Length, 6);
        Assert.Equal("0:00.000 / 0:01.000", sound.Time);
        Assert.False(sound.Playing);

        sound.Play(0.5);
        Assert.True(sound.Playing);
        Assert.Equal(0.5, sound.Position, 6);

        // Waiting for its first frame, it is playing, where it was asked to start.
        sound.Follow(inspected);
        Assert.True(sound.Playing);
        Assert.Equal(0.5, sound.Position, 6);
        Until(world, () =>
        {
            sound.Follow(inspected);
            return sound.Position > 0.55;
        });

        // Looped, it goes round: past its end and back near its start, playing all along.
        sound.Loop = true;
        bool late = false;
        Until(world, () =>
        {
            sound.Follow(inspected);
            late |= sound.Position > 0.8;
            return late && sound.Position < 0.4 && sound.Playing;
        });

        sound.Stop();
        Assert.False(sound.Playing);
        Assert.Equal(0.0, sound.Position);
        sound.Loop = false;

        // Played once, it ends, its playhead back at the start.
        sound.Play(0.8);
        Until(world, () =>
        {
            sound.Follow(inspected);
            return !sound.Playing;
        });
        Assert.Equal(0.0, sound.Position);

        // Imported, the import is what is read.
        inspected.Compression = AudioCompression.Adpcm;
        inspected.Apply.Execute(null);
        Landed(editor);
        sound.Follow(inspected);
        sound.Finish();
        sound.Follow(inspected);
        Assert.StartsWith("ADPCM · 8,000 Hz · Mono · 0:01.000 · ", sound.Info, StringComparison.Ordinal);

        // Imported again into the same file, as PCM: read again.
        inspected.Compression = AudioCompression.Pcm;
        inspected.Apply.Execute(null);
        Landed(editor);
        sound.Follow(inspected);
        sound.Finish();
        sound.Follow(inspected);
        Assert.StartsWith("PCM · 8,000 Hz · Mono · 0:01.000 · ", sound.Info, StringComparison.Ordinal);

        sound.Play();
        sound.Follow(null);
        Assert.Null(sound.Shown);
        Assert.False(sound.Playing);
        Assert.Null(sound.Peaks);
        Assert.Equal("Reading", sound.Info);
    }

    /// <summary>A clip whose file is no sound says it cannot be read; the names and times are the preview's.</summary>
    [Fact]
    public void AClipThatIsNoSoundCannotBeRead()
    {
        File.WriteAllText(Path.Combine(Assets, "audio", "noise.wav"), "not a sound");
        EditorViewModel editor = Editor(Project());
        AudioClipViewModel inspected = Picked(editor, "audio/noise.wav");
        editor.Sounds.Follow(inspected);
        editor.Sounds.Finish();
        editor.Sounds.Follow(inspected);
        Assert.StartsWith("Cannot be read: ", editor.Sounds.Info, StringComparison.Ordinal);
        Assert.Null(editor.Sounds.Peaks);
        Assert.Equal(0.0, editor.Sounds.Length);

        Assert.Equal(["PCM", "ADPCM", "Vorbis", "MP3", "FLAC", "Sound"], new[] { AudioCodec.Pcm, AudioCodec.Adpcm, AudioCodec.Vorbis, AudioCodec.Mp3, AudioCodec.Flac, AudioCodec.Other }.Select(SoundPreview.NameOf));
        Assert.Equal("1:05.250", SoundPreview.Clock(65.25));
        Assert.Equal("0:00.000", SoundPreview.Clock(-1));
    }

    /// <summary>
    /// Played and stopped as the editor runs them - each frame's poll posted before a click's work,
    /// all of it run after - Stop stops at the first click, its playhead at the start, and Play plays
    /// again at the first: a poll posted before a click says nothing after it.
    /// </summary>
    [Fact]
    public void StopStopsAtTheFirstClickAsTheEditorRunsIt()
    {
        World world = Project();
        var queued = new Queued(world);
        var editor = new EditorViewModel(queued);
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        AudioClipViewModel inspected = Picked(editor, "audio/theme.wav");
        queued.Run();
        SoundPreview sound = editor.Sounds;
        sound.Follow(inspected);
        sound.Finish();

        // A frame: the poll, Play clicked, then the engine running both.
        sound.Follow(inspected);
        sound.Play();
        queued.Run();
        Until(world, () =>
        {
            sound.Follow(inspected);
            queued.Run();
            return sound.Position > 0.2;
        });

        // A frame: the poll, Stop clicked, then the engine.
        sound.Follow(inspected);
        sound.Stop();
        queued.Run();
        Assert.False(sound.Playing);
        Assert.Equal(0.0, sound.Position);
        for (int frame = 0; frame < 3; frame++)
        {
            sound.Follow(inspected);
            queued.Run();
            world.RunBevyFrame();
        }

        Assert.False(sound.Playing);

        // And Play plays again at the first click.
        sound.Follow(inspected);
        sound.Play();
        queued.Run();
        Assert.True(sound.Playing);
        Until(world, () =>
        {
            sound.Follow(inspected);
            queued.Run();
            return sound.Position > 0.1;
        });
        Assert.True(sound.Playing);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>An engine thread as the editor's is: posted work queued, and run together when the frame says.</summary>
    private sealed class Queued(World world) : IEngineGateway
    {
        private readonly Queue<Action<World>> _work = new();

        public void Post(Action<World> work) => _work.Enqueue(work);

        /// <summary>Runs what was posted, in the order it was.</summary>
        public void Run()
        {
            while (_work.TryDequeue(out Action<World>? work))
            {
                work(world);
            }
        }
    }
}
