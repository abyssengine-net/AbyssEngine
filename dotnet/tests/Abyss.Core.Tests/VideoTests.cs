using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// Video Players from C#: their fields named as files and entities, what code asks of one refused with why where
/// it cannot be, its track settings kept before its video plays, and the rows laid out as the engine's. Decoding
/// itself is the engine's own tests' (<c>abyss_core::video</c>).
/// </summary>
public sealed class VideoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-video-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public VideoTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "videos"));
        File.WriteAllText(Path.Combine(_root, "videos", "broken.mp4"), "plain words, no movie");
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

    /// <summary>What a player is doing, and one of its tracks, cross as records laid out as the engine writes them (<c>abyss_ffi::video</c>'s own test).</summary>
    [Fact]
    public unsafe void TheRecordsAreLaidOutAsTheEngineWritesThem()
    {
        Assert.Equal(32, sizeof(NativeVideoStatus));
        Assert.Equal(16, (int)Marshal.OffsetOf<NativeVideoStatus>(nameof(NativeVideoStatus.Time)));
        Assert.Equal(24, (int)Marshal.OffsetOf<NativeVideoStatus>(nameof(NativeVideoStatus.Length)));
        Assert.Equal(20, sizeof(NativeVideoTrack));
        Assert.Equal(16, (int)Marshal.OffsetOf<NativeVideoTrack>(nameof(NativeVideoTrack.Volume)));
    }

    /// <summary>A Video Player names its video and its render texture as files, and an Audio Source the player it plays along with as an entity.</summary>
    [Fact]
    public void APlayersFieldsNameFilesAndAnEntity()
    {
        World world = Ready();
        IReadOnlyList<FieldHint> player = world.HintsOf(world.ComponentByName("VideoPlayer")!.Value);
        Assert.Contains(player, hint => hint is { Field: "video", Asset: FieldAsset.Video });
        Assert.Contains(player, hint => hint is { Field: "target_texture", Asset: FieldAsset.RenderTexture });
        IReadOnlyList<FieldHint> source = world.HintsOf(world.ComponentByName("AudioSource")!.Value);
        Assert.Contains(source, hint => hint is { Field: "video", Entity: true });
    }

    /// <summary>A video is a file of its own kind, by its extension.</summary>
    [Fact]
    public void AVideoIsKnownByItsExtension()
    {
        Assert.True(VideoFiles.Is("cutscenes/intro.mp4"));
        Assert.True(VideoFiles.Is("INTRO.M4V"));
        Assert.False(VideoFiles.Is("intro.mov"));
        Assert.False(VideoFiles.Is("music.ogg"));
    }

    /// <summary>
    /// Code asks only a Video Player: an entity without one is refused with why. One with no video plays nothing,
    /// has no tracks to tell, and keeps what code set of its tracks for when it plays.
    /// </summary>
    [Fact]
    public void CodeAsksAVideoPlayerAndItSaysWhatItHas()
    {
        World world = Ready();
        ulong bare = Spawned(world, [], null);
        AbyssException refused = Assert.Throws<AbyssException>(() => world.Videos.Play(bare));
        Assert.Equal(AbyssStatus.Video, refused.Status);
        Assert.Contains("has no Video Player", refused.Message, StringComparison.Ordinal);

        ulong player = Player(world, null);
        Assert.Equal(VideoState.Stopped, world.Videos.StateOf(player));
        Assert.Equal(0, world.Videos.TrackCountOf(player));
        Assert.Null(world.Videos.TrackOf(player, 0));
        world.Videos.SetTrackMuted(player, 3, true);
        world.Videos.SetTrackVolume(player, 3, 0.5f);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Videos.SetTrackVolume(player, 0, -1f));
        AbyssException past = Assert.Throws<AbyssException>(() => world.Videos.SetTrackMuted(player, 300, true));
        Assert.Equal(AbyssStatus.Video, past.Status);

        world.Videos.Play(player);
        Frames(world, 3);
        Assert.Equal(VideoState.Stopped, world.Videos.StateOf(player));
    }

    /// <summary>A video whose file is no MP4 is asked to play and found unplayable: it stops waiting, and tells no tracks.</summary>
    [Fact]
    public void AVideoThatCannotBeReadStopsWaiting()
    {
        World world = Ready();
        AssetDatabase database = AssetDatabase.Open(_root);
        world.UseAssetIndex(database);
        ulong player = Player(world, (database.IdOf("videos/broken.mp4"), database));

        world.Videos.Play(player);
        Assert.Equal(VideoState.Waiting, world.Videos.StateOf(player));
        Until(world, () => world.Videos.StateOf(player) == VideoState.Stopped);
        Assert.Equal(0, world.Videos.TrackCountOf(player));
        Assert.Null(world.Videos.TrackOf(player, 0));
    }

    /// <summary>
    /// Code plays a video by its key, by its identity or its address, which the player names from then on; a track's
    /// key finds the track on a player naming its video, and is refused on one naming another. What code set of the
    /// tracks is kept as the same video plays again, and forgotten as another does; and a key naming no video is refused.
    /// </summary>
    [Fact]
    public void AVideoIsPlayedByItsKeyAndATrackByItsOwn()
    {
        File.WriteAllBytes(Path.Combine(_root, "videos", "intro.mp4"), TestMovies.Header(2, "Music", "Voices"));
        File.WriteAllBytes(Path.Combine(_root, "videos", "outro.mp4"), TestMovies.Header(1, "Music"));
        World world = Ready();
        AssetDatabase database = AssetDatabase.Open(_root);
        world.UseAssetIndex(database);
        world.SceneLoader.Database = database;
        AssetGuid intro = database.IdOf("videos/intro.mp4");
        var voices = new VideoTrackKey("Voices", 1, intro.ToString());
        var outroMusic = new VideoTrackKey("Music", 0, database.IdOf("videos/outro.mp4").ToString());
        ulong player = Player(world, null);

        world.Videos.Play(player, VideoAddress.FromId(intro));
        Until(world, () => world.Videos.TrackCountOf(player) == 2);
        Assert.Equal(("Voices", true), (world.Videos.TrackOf(player, voices)?.Name, world.Videos.TrackOf(player, voices)?.Muted));
        AbyssException another = Assert.Throws<AbyssException>(() => world.Videos.SetTrackMuted(player, outroMusic, true));
        Assert.Equal(AbyssStatus.Video, another.Status);

        world.Videos.SetTrackMuted(player, voices, false);
        world.Videos.Play(player, new VideoAddress("videos/intro.mp4"));
        Assert.False(world.Videos.TrackOf(player, voices)?.Muted);

        world.Videos.Play(player, new VideoAddress("videos/outro.mp4"));
        Until(world, () => world.Videos.TrackCountOf(player) == 1);
        Assert.Throws<AbyssException>(() => world.Videos.TrackOf(player, voices));
        world.Videos.Play(player, VideoAddress.FromId(intro));
        Until(world, () => world.Videos.TrackCountOf(player) == 2);
        Assert.True(world.Videos.TrackOf(player, voices)?.Muted);

        Assert.Throws<ArgumentException>(() => world.Videos.Play(player, new VideoAddress("videos/nowhere.mp4")));
    }

    /// <summary>A Video Player, its video as <paramref name="video"/> names it where it does, not playing on awake.</summary>
    private static ulong Player(World world, (AssetGuid Id, AssetDatabase Database)? video)
    {
        List<SceneField> fields = [new SceneField("play_on_awake", [0])];
        if (video is var (id, _))
        {
            fields.Add(SceneField.Referring("video", FieldAsset.Video, id, "videos/broken.mp4"));
        }

        return Spawned(world, [new SceneComponent { Name = "VideoPlayer", Fields = fields }], video?.Database);
    }

    /// <summary>An entity with a Transform and <paramref name="components"/>, as a scene makes one.</summary>
    private static ulong Spawned(World world, List<SceneComponent> components, AssetDatabase? database)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Entity",
            Components = [new SceneComponent { Name = "Transform", Fields = [] }, .. components],
        });
        SceneLoad load = database is null ? SceneFile.Apply(world, document) : SceneFile.Apply(world, document, database);
        return load.Entities[0];
    }

    private World Ready()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        return world;
    }

    private static void Frames(World world, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
        }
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
}
