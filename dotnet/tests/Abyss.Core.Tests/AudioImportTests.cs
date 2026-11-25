namespace Abyss.Core.Tests;

/// <summary>
/// How a sound clip is kept, as its sidecar says: written into its import block only when it says
/// anything, read back as the project is opened again, kept beside what else the sidecar says, and a
/// load type that is not one said in the notes.
/// </summary>
public sealed class AudioImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-audio-import-{Guid.NewGuid():N}");

    public AudioImportTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "audio"));
        File.WriteAllBytes(Path.Combine(_root, "audio", "theme.ogg"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_root, "audio", "hit.wav"), [1, 2, 3]);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private string Sidecar(string path) => File.ReadAllText(Path.Combine(_root, path) + AssetDatabase.Sidecar);

    /// <summary>The engine plays WAV, OGG, MP3 and FLAC, whatever the case of the extension.</summary>
    [Fact]
    public void ASoundClipIsKnownByItsExtension()
    {
        Assert.True(AudioImport.IsAudio("audio/a.wav"));
        Assert.True(AudioImport.IsAudio("audio/a.OGG"));
        Assert.True(AudioImport.IsAudio("a.mp3"));
        Assert.True(AudioImport.IsAudio("a.flac"));
        Assert.False(AudioImport.IsAudio("a.png"));
        Assert.False(AudioImport.IsAudio("a.wav.abyss"));
    }

    /// <summary>
    /// A clip's load type is written by its name and read back as the project is opened again; the
    /// default says nothing, so the sidecar has no import block; and what else it says is kept.
    /// </summary>
    [Fact]
    public void ALoadTypeIsWrittenAndReadBack()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("audio/theme.ogg");
        Assert.Equal(AudioImport.Default, database.AudioOf("audio/theme.ogg"));
        Assert.DoesNotContain("import", Sidecar("audio/theme.ogg"), StringComparison.Ordinal);

        Assert.True(database.SetAudio("audio/theme.ogg", new AudioImport(AudioLoadType.Streaming)));
        Assert.Contains("\"loadType\": \"Streaming\"", Sidecar("audio/theme.ogg"), StringComparison.Ordinal);
        Assert.Equal(AudioLoadType.Streaming, database.AudioOf("audio/theme.ogg").LoadType);
        Assert.Equal(AudioLoadType.Streaming, database.AudioOf("audio/theme.ogg").Settings.LoadType);

        AssetDatabase reopened = AssetDatabase.Open(_root);
        Assert.Equal(AudioLoadType.Streaming, reopened.AudioOf("audio/theme.ogg").LoadType);
        Assert.Equal(id, reopened.IdOf("audio/theme.ogg"));

        Assert.True(reopened.SetAudio("audio/theme.ogg", AudioImport.Default));
        Assert.DoesNotContain("import", Sidecar("audio/theme.ogg"), StringComparison.Ordinal);
        Assert.True(AssetDatabase.Open(_root).AudioOf("audio/theme.ogg").SaysNothing);
    }

    /// <summary>
    /// A clip's load type is kept when another setting of its sidecar is written, or its address, and
    /// copied with it to a copy of the clip.
    /// </summary>
    [Fact]
    public void ALoadTypeIsKeptByOtherWritesAndCopies()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAudio("audio/hit.wav", new AudioImport(AudioLoadType.CompressedInMemory)));
        Assert.True(database.Set("audio/hit.wav", ImportSettings.NothingSaid));
        Assert.True(database.SetAddress("audio/hit.wav", new AssetAddress("hit")));
        Assert.Equal(AudioLoadType.CompressedInMemory, AssetDatabase.Open(_root).AudioOf("audio/hit.wav").LoadType);

        File.Copy(Path.Combine(_root, "audio", "hit.wav"), Path.Combine(_root, "audio", "hit 1.wav"));
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "audio", "hit.wav"), Path.Combine(_root, "audio", "hit 1.wav")));
        Assert.Equal(AudioLoadType.CompressedInMemory, AssetDatabase.Open(_root).AudioOf("audio/hit 1.wav").LoadType);
    }

    /// <summary>
    /// How a clip is encoded is written beside its load type, each part only where it is not the
    /// default, and read back as the project is opened again; the default writes nothing.
    /// </summary>
    [Fact]
    public void AnEncodingIsWrittenAndReadBack()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        var vorbis = new AudioImport(AudioLoadType.Streaming, new AudioEncoding(AudioCompression.Vorbis, 40, 22_050, true));
        Assert.True(database.SetAudio("audio/theme.ogg", vorbis));
        string written = Sidecar("audio/theme.ogg");
        Assert.Contains("\"compression\": \"Vorbis\"", written, StringComparison.Ordinal);
        Assert.Contains("\"quality\": 40", written, StringComparison.Ordinal);
        Assert.Contains("\"sampleRate\": 22050", written, StringComparison.Ordinal);
        Assert.Contains("\"forceToMono\": true", written, StringComparison.Ordinal);
        Assert.Equal(vorbis, AssetDatabase.Open(_root).AudioOf("audio/theme.ogg"));

        var pcm = new AudioImport(AudioLoadType.DecompressOnLoad, AudioEncoding.Default with { Compression = AudioCompression.Pcm });
        Assert.True(database.SetAudio("audio/theme.ogg", pcm));
        written = Sidecar("audio/theme.ogg");
        Assert.Contains("\"compression\": \"Pcm\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("quality", written, StringComparison.Ordinal);
        Assert.DoesNotContain("sampleRate", written, StringComparison.Ordinal);
        Assert.DoesNotContain("forceToMono", written, StringComparison.Ordinal);
        Assert.DoesNotContain("loadType", written, StringComparison.Ordinal);
        Assert.Equal(pcm, AssetDatabase.Open(_root).AudioOf("audio/theme.ogg"));
        Assert.False(pcm.SaysNothing);
    }

    /// <summary>
    /// An encoding imports for any format but As Encoded; As Encoded, asking for mono or a lower
    /// sample rate asks in vain; and what changes an import is its quality only for Vorbis.
    /// </summary>
    [Fact]
    public void AnEncodingSaysWhetherItImports()
    {
        AudioEncoding none = AudioEncoding.Default;
        Assert.Equal((AudioCompression.AsEncoded, 70, 0, false), (none.Compression, none.Quality, none.SampleRate, none.ForceToMono));
        Assert.False(none.Imports);
        Assert.False(none.AsksInVain);
        Assert.True((none with { ForceToMono = true }).AsksInVain);
        Assert.True((none with { SampleRate = 11_025 }).AsksInVain);
        Assert.False((none with { Compression = AudioCompression.Adpcm, ForceToMono = true }).AsksInVain);
        Assert.True((none with { Compression = AudioCompression.Pcm }).Imports);

        Assert.Equal(0, (none with { Compression = AudioCompression.Adpcm, Quality = 30 }).Made().Quality);
        Assert.Equal(30, (none with { Compression = AudioCompression.Vorbis, Quality = 30 }).Made().Quality);

        NativeAudioImportSettings native = (none with { Compression = AudioCompression.Vorbis, Quality = 500, SampleRate = 8_000, ForceToMono = true }).Native();
        Assert.Equal((1u, 100u, 8_000u, 1u), (native.Compression, native.Quality, native.SampleRate, native.ForceToMono));
        Assert.Equal(0u, (none with { SampleRate = -3 }).Native().SampleRate);
    }

    /// <summary>
    /// A compression, a quality or a sample rate that is not one is read as the default, and said in
    /// the notes, the rest of the block read as it says.
    /// </summary>
    [Fact]
    public void AnEncodingThatIsNotOneIsSaid()
    {
        foreach ((string key, string value, string said) in new[]
        {
            ("compression", "\"Loud\"", "compression"),
            ("compression", "1", "compression"),
            ("quality", "0", "a quality"),
            ("quality", "101", "a quality"),
            ("quality", "\"70\"", "a quality"),
            ("sampleRate", "0", "a sample rate"),
            ("sampleRate", "1.5", "a sample rate"),
        })
        {
            File.WriteAllText(
                Path.Combine(_root, "audio", "theme.ogg") + AssetDatabase.Sidecar,
                $$"""{ "version": 1, "guid": "{{Guid.NewGuid():N}}", "import": { "loadType": "Streaming", "{{key}}": {{value}} } }""");

            AssetDatabase database = AssetDatabase.Open(_root);
            Assert.Equal(new AudioImport(AudioLoadType.Streaming), database.AudioOf("audio/theme.ogg"));
            Assert.Contains(database.Notes, note => note.Contains(said, StringComparison.Ordinal) && note.Contains(value, StringComparison.Ordinal));
        }
    }

    /// <summary>A load type that is not one is read as the default, and said in the notes; a number is not a name.</summary>
    [Fact]
    public void ALoadTypeThatIsNotOneIsSaid()
    {
        foreach (string written in new[] { "\"Loud\"", "\"2\"", "2" })
        {
            File.WriteAllText(
                Path.Combine(_root, "audio", "theme.ogg") + AssetDatabase.Sidecar,
                $$"""{ "version": 1, "guid": "{{Guid.NewGuid():N}}", "import": { "loadType": {{written}} } }""");

            AssetDatabase database = AssetDatabase.Open(_root);
            Assert.True(database.AudioOf("audio/theme.ogg").SaysNothing, written);
            Assert.Contains(database.Notes, note => note.Contains("load type", StringComparison.Ordinal));
        }
    }
}
