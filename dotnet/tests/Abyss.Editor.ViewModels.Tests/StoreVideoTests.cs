using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A store page's video as the Package Manager plays it. The engine's own tests play a whole video; these play the
/// header of one, whose picture's size is known as it opens and whose decoder then finds nothing to decode.
/// </summary>
public sealed class StoreVideoTests : IDisposable
{
    private const uint Texture = 9;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-store-video-{Guid.NewGuid():N}");
    private readonly ConcurrentDictionary<string, int> _downloads = new(StringComparer.Ordinal);
    private readonly World _world;

    public StoreVideoTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        _world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Shown, a video is its poster until it is played; played, it is downloaded, once, and opened in the texture the
    /// panel draws, its picture's size known; one the engine cannot play on says why, and played again is opened again
    /// from the file kept; and another shown forgets it.
    /// </summary>
    [Fact]
    public void AVideoIsDownloadedOnceAndOpenedAsItIsPlayed()
    {
        StoreVideo video = Video();
        StoreMedia clip = Media("clip");

        video.Follow(clip, Texture);
        Assert.Same(clip, video.Shown);
        Assert.False(video.Playing);
        Assert.False(video.Showing);
        Assert.Equal(VideoState.Stopped, video.Status.State);

        video.Toggle();
        Assert.True(video.Fetching);
        Assert.True(video.Playing);
        Until(video, clip, () => !video.Fetching);
        Assert.Equal((64, 48), (video.Status.Width, video.Status.Height));
        Assert.Equal(2.0, video.Status.Length, 1);

        // Its decoder finds no picture in it, and it stops, saying so.
        Until(video, clip, () => video.Problem is not null);
        Assert.False(video.Showing);
        Assert.False(video.Playing);

        // Played again, it is opened again from the file kept.
        video.Toggle();
        Assert.Null(video.Problem);
        Until(video, clip, () => video.Problem is not null);
        Assert.Equal(1, _downloads["clip"]);

        StoreMedia other = Media("noise");
        video.Follow(other, Texture);
        Assert.Same(other, video.Shown);
        Assert.Null(video.Problem);
        Assert.Equal(VideoState.Stopped, video.Status.State);
    }

    /// <summary>A video that cannot be downloaded, or is no video, says why, and shows its poster.</summary>
    [Fact]
    public void AVideoThatCannotBePlayedSaysWhy()
    {
        StoreVideo video = Video();
        StoreMedia lost = Media("lost");
        video.Follow(lost, Texture);
        video.Toggle();
        Until(video, lost, () => video.Problem is not null);
        Assert.Equal("lost.mp4 could not be downloaded: 404 Not Found.", video.Problem);
        Assert.False(video.Playing);

        StoreMedia noise = Media("noise");
        video.Follow(noise, Texture);
        video.Toggle();
        Until(video, noise, () => video.Problem is not null);
        Assert.StartsWith("The video cannot be played: ", video.Problem, StringComparison.Ordinal);
        Assert.False(video.Showing);

        video.Follow(null, Texture);
        Assert.Null(video.Shown);
        Assert.Null(video.Problem);
    }

    private StoreVideo Video()
    {
        var files = new StoreMediaFiles(Path.Combine(_root, "media"), (url, file, most, _) =>
        {
            string name = Path.GetFileNameWithoutExtension(url.AbsolutePath);
            _downloads.AddOrUpdate(name, 1, (_, count) => count + 1);
            Assert.Equal(StoreVideo.MostBytes, most);
            byte[] bytes = name switch
            {
                "clip" => Header(64, 48, 2.0),
                "noise" => "not a video at all"u8.ToArray(),
                _ => throw new SiteException($"{name}.mp4 could not be downloaded: 404 Not Found."),
            };
            File.WriteAllBytes(file, bytes);
            return Task.CompletedTask;
        });
        return new StoreVideo(new Immediately(_world), () => files);
    }

    private static StoreMedia Media(string name) =>
        new(name, StoreMediaKind.Video, new Uri($"https://media.test/{name}.mp4?signed=1"), new Uri($"https://media.test/{name}.png"), name, 64, 48, 2.0, [], 100);

    /// <summary>An MP4's header with one picture track, H.264 of <paramref name="width"/> by <paramref name="height"/>, and no pictures.</summary>
    private static byte[] Header(ushort width, ushort height, double seconds)
    {
        uint length = (uint)(seconds * 1000);

        // mvhd, version 0: its flags, two times, the time scale and the duration, then the rest of its 100 bytes.
        byte[] movie = Box("mvhd", Words(0, 0, 0, 1000, length), new byte[80]);

        // tkhd, version 0, enabled: its flags, two times, the track's id, a reserved word and the duration, then the
        // rest of its 84 bytes.
        byte[] header = Box("tkhd", Words(1, 0, 0, 1, 0, length), new byte[60]);
        byte[] media = Box("mdhd", Words(0, 0, 0, 1000, length), [0x55, 0xC4, 0, 0]);
        byte[] handler = Box("hdlr", Words(0, 0), "vide"u8.ToArray(), new byte[12], [0]);

        // A visual sample entry: 6 reserved bytes and a data reference index, 16 bytes predefined and reserved, the
        // width and the height, then the rest of its 78 bytes.
        byte[] size = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(size, width);
        BinaryPrimitives.WriteUInt16BigEndian(size.AsSpan(2), height);
        byte[] entry = Box("avc1", new byte[6], [0, 1], new byte[16], size, new byte[50]);
        byte[] table = Box("stbl", Box("stsd", Words(0, 1), entry));
        byte[] track = Box("trak", header, Box("mdia", media, handler, Box("minf", table)));
        return [.. Box("ftyp", "isom"u8.ToArray(), Words(0)), .. Box("moov", movie, track)];
    }

    private static byte[] Box(string kind, params byte[][] parts)
    {
        byte[] box = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(kind), .. parts.SelectMany(part => part)];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        return box;
    }

    private static byte[] Words(params uint[] words)
    {
        byte[] bytes = new byte[words.Length * 4];
        for (int at = 0; at < words.Length; at++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at * 4), words[at]);
        }

        return bytes;
    }

    /// <summary>Follows the video a frame at a time until <paramref name="done"/>, as the Package Manager does.</summary>
    private void Until(StoreVideo video, StoreMedia shown, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            video.Follow(shown, Texture);
            _world.RunBevyFrame();
            _world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
