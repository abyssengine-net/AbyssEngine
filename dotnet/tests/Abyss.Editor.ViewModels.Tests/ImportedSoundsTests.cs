using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's bleeps: a <c>.bleeps</c> is made into a high bleep, kept as it is, a low one in stereo,
/// encoded as Vorbis and streamed, and an icon of a pixel.
/// </summary>
[Imports(".bleeps", Title = "Bleeps")]
public sealed class BleepImporter : FileImporter
{
    /// <summary>A sine of <paramref name="hertz"/>, a quarter of a second at 8000 frames a second, a sample for each channel.</summary>
    public static float[] Tone(float hertz, int channels)
    {
        float[] samples = new float[2000 * channels];
        for (int at = 0; at < samples.Length; at++)
        {
            samples[at] = 0.5f * MathF.Sin(2f * MathF.PI * hertz * (at / channels) / 8000f);
        }

        return samples;
    }

    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        context.AddSound("High", new ImportedSound(8000, 1, Tone(880f, 1)));
        context.AddSound("Low", new ImportedSound(8000, 2, Tone(110f, 2)) { Compression = AudioCompression.Vorbis, LoadType = AudioLoadType.Streaming });
        context.AddImage("Icon", new ImportedImage(1, 1, [255, 255, 255, 255]));
    }
}

/// <summary>
/// The sounds a package's or the game's importer makes of a file: kept in the file's sidecar, played by
/// the world under <c>file#label</c> and the file's own path for the first, as they were kept; each
/// with an identity of its own a source's clip names it by; shown under the file in the Project panel
/// and offered by a sound's slot; and packed so a game played from its packs alone plays them the same.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedSoundsTests : IDisposable
{
    private const string Bleeps = "sfx/ui.bleeps";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-sounds-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedSoundsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "sfx"));
        File.WriteAllText(Path.Combine(Assets, "sfx", "ui.bleeps"), "two bleeps\n");
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Packed => Path.Combine(_game, "build", Pack.Main);

    public void Dispose()
    {
        AssetShelf.ImportedExtensions = new HashSet<string>();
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

    [Fact]
    public void AnImportersSoundsAreKeptPlayedShownAndPacked()
    {
        World world = Made(Assets);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<BleepImporter>();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        editor.Refresh();
        editor.Show();
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Bleeps));

        // What it made, in its sidecar; each sound with an identity of its own.
        AssetDatabase database = editor.Project.Database;
        Assert.Equal(
            [new MadeAsset("High", ImportedKind.Sound), new MadeAsset("Low", ImportedKind.Sound), new MadeAsset("Icon", ImportedKind.Image)],
            AssetDatabase.Open(Assets).MadeOf(Bleeps));
        AssetGuid file = database.IdOf(Bleeps);
        AssetGuid high = AssetGuid.OfPart(file, "High");
        Assert.Equal((high, Bleeps + "#High"), (database.IdOf(Bleeps + "#High"), database.PathOf(high)));
        Assert.Equal(file, database.IdOf(Bleeps + "#Icon"));
        Assert.Equal([Bleeps + "#High", Bleeps + "#Low"], database.Parts.Select(part => part.Path).Order());

        // Played by the world under file#label and the file's own path, as each was kept.
        Assert.Equal((0.25, AudioLoadType.DecompressOnLoad), Info(world, world.LoadAudioClip(Bleeps + "#High")));
        Assert.Equal((0.25, AudioLoadType.Streaming), Info(world, world.LoadAudioClip(Bleeps + "#Low")));
        Assert.Equal((0.25, AudioLoadType.DecompressOnLoad), Info(world, world.LoadAudioClip(Bleeps)));


        // A game played from the project's folders, told every identity as the editor tells its world,
        // plays one a source names by its identity, as the editor kept it.
        World folders = Made(Assets);
        folders.SceneLoader.Database = database;
        folders.UseAssetIndex(database);
        foreach (ImportedSoundFile sound in editor.Files.SoundsOf(Bleeps))
        {
            folders.UseImportedAudio($"{Bleeps}#{sound.Label}", sound.Artifact);
        }

        ulong source = Source(folders, high);
        Until(folders, () => folders.Audio.StateOf(folders.Audio.SoundOf(source)) == SoundState.Playing);

        // Shown under the file, offered by a sound's slot, said in the file's Inspector.
        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.AssetPath == Bleeps);
        IReadOnlyList<ProjectItemViewModel> parts = editor.Project.ImportedOf(entry);
        Assert.Equal(["High", "Low", "Icon"], parts.Select(part => part.Name));
        Assert.Equal([(8000U, 1U), (8000U, 2U)], parts.OfType<ImportedPartViewModel>().Where(part => part.Sound is not null).Select(part => (part.Sound!.SampleRate, part.Sound.Channels)));
        Assert.Equal([Bleeps + "#High", Bleeps + "#Low"], editor.Project.ImportedSoundParts);
        editor.Project.OpenFolder(editor.Project.FolderAt(entry.Path[..entry.Path.LastIndexOf('/')])!);
        editor.Project.Picked = editor.Project.Entries.Single(each => each.Path == entry.Path);
        editor.Show();
        ImportedFileViewModel inspected = Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
        Assert.Equal((AudioCompression.Vorbis, AudioLoadType.Streaming), (inspected.SoundOf("Low")?.Compression, inspected.SoundOf("Low")?.LoadType));

        // Packed with the file, the file's own path standing for its first, and played the same by a
        // game whose folder holds nothing: by path and by identity.
        Assert.True(database.SetAddress(Bleeps, new AssetAddress("sfx/ui")));
        editor.Show();
        editor.Pack.Start(Packed);
        editor.Textures.Finish();
        editor.Show();
        editor.Pack.Finish();
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Audio, pack.Find(Bleeps + "#High").Kind);
            Assert.Equal(PackEntryKind.Audio, pack.Find(Bleeps + "#Low").Kind);
            Assert.Equal(PackEntryKind.Audio, pack.Find(Bleeps).Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find(Bleeps + "#Icon").Kind);
        }

        World player = Made(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal((0.25, AudioLoadType.Streaming), Info(player, player.LoadAudioClip(Bleeps + "#Low")));
        Assert.Equal((0.25, AudioLoadType.DecompressOnLoad), Info(player, player.LoadAudioClip(new AudioAddress("sfx/ui", file.ToString()))));
        Assert.Equal((0.25, AudioLoadType.DecompressOnLoad), Info(player, player.LoadAudioClip(new AudioClipRef(high))));
        ulong played = Source(player, AssetGuid.OfPart(file, "Low"));
        Until(player, () => player.Audio.StateOf(player.Audio.SoundOf(played)) == SoundState.Playing);
    }

    /// <summary>A world reading <paramref name="assets"/>, made where it is not there, let go of with the test.</summary>
    private World Made(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>How long <paramref name="clip"/> is, in seconds to a thousandth, and how it is kept, once loaded.</summary>
    private static (double Seconds, AudioLoadType? Kept) Info(World world, AudioClipId clip)
    {
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        Assert.Equal(AssetState.Loaded, world.StateOf(clip));
        (TimeSpan duration, AudioLoadType? kept) = world.InfoOf(clip)!.Value;
        return (Math.Round(duration.TotalSeconds, 3), kept);
    }

    /// <summary>An entity with an Audio Source naming the clip of <paramref name="clip"/>, playing on awake.</summary>
    private static ulong Source(World world, AssetGuid clip)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Bleeper",
            Components = [new SceneComponent { Name = "Transform", Fields = [] }, new SceneComponent { Name = "AudioSource", Fields = [SceneField.Referring("clip", FieldAsset.Audio, clip, string.Empty)] }],
        });
        return SceneFile.Apply(world, document).Entities[0];
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.Tick();
            world.RunBevyFrame();
            Thread.Sleep(0);
        }

        Assert.True(done(), "it came to be");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
