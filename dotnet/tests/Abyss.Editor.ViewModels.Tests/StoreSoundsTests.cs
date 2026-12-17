using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A store page's playlist as the Package Manager plays it.</summary>
public sealed class StoreSoundsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-store-sounds-{Guid.NewGuid():N}");
    private readonly ConcurrentDictionary<string, int> _downloads = new(StringComparer.Ordinal);
    private readonly World _world;

    public StoreSoundsTests()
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
    /// A sound is downloaded the first time it is played, once, and played; its button holds it and plays it on; a
    /// click on its waveform plays it from there; one that ends plays the next, and the last stays picked; and let
    /// go of, nothing is picked.
    /// </summary>
    [Fact]
    public void ThePlaylistPlaysEachSoundInTurn_HeldAndSoughtAsAsked()
    {
        StoreSounds sounds = Sounds();
        StoreMedia theme = Sound("theme", 1.0);
        StoreMedia hit = Sound("hit", 0.25);
        IReadOnlyList<StoreMedia> list = [theme, hit];

        sounds.Follow(list);
        Assert.Null(sounds.Current);
        sounds.Play(theme);
        Assert.Same(theme, sounds.Current);
        Assert.True(sounds.Playing);
        Until(sounds, list, () => sounds.Position > 0.2);
        Assert.False(sounds.Fetching);

        // Held, it stays where it was; played on, it moves again.
        sounds.Toggle(theme);
        Assert.False(sounds.Playing);
        Frames(sounds, list, 3);
        Assert.False(sounds.Playing);
        double held = sounds.Position;
        Assert.True(held > 0.2, $"held at {held}");
        Frames(sounds, list, 5);
        Assert.Equal(held, sounds.Position, 2);
        sounds.Toggle(theme);
        Assert.True(sounds.Playing);
        Until(sounds, list, () => sounds.Position > held + 0.1);

        // A click on the last sound's waveform plays it from there; at its end it stays picked.
        sounds.Seek(hit, 0.5);
        Assert.Same(hit, sounds.Current);
        Assert.Equal(0.125, sounds.Position, 3);
        Until(sounds, list, () => !sounds.Playing);
        Assert.Same(hit, sounds.Current);
        Assert.Equal(0.0, sounds.Position);

        // The first played to its end plays the next.
        sounds.Play(theme, 0.8);
        Until(sounds, list, () => sounds.Current == hit && sounds.Playing);

        Assert.Equal(1, _downloads["theme"]);
        Assert.Equal(1, _downloads["hit"]);

        sounds.Release();
        Assert.Null(sounds.Current);
        Assert.False(sounds.Playing);
    }

    /// <summary>A sound that cannot be downloaded, or is no sound, says why and plays nothing; the next is played as asked.</summary>
    [Fact]
    public void ASoundThatCannotBePlayedSaysWhy()
    {
        StoreSounds sounds = Sounds();
        StoreMedia lost = Sound("lost", 1.0);
        StoreMedia noise = Sound("noise", 1.0);
        StoreMedia hit = Sound("hit", 0.25);
        IReadOnlyList<StoreMedia> list = [lost, noise, hit];

        sounds.Follow(list);
        sounds.Play(lost);
        Until(sounds, list, () => sounds.ProblemOf(lost) is not null);
        Assert.Equal("lost.wav could not be downloaded: 404 Not Found.", sounds.ProblemOf(lost));
        Assert.False(sounds.Playing);

        sounds.Play(noise);
        Until(sounds, list, () => sounds.ProblemOf(noise) is not null);
        Assert.False(sounds.Playing);
        Assert.Same(noise, sounds.Current);

        sounds.Play(hit);
        Assert.Null(sounds.ProblemOf(hit));
        Until(sounds, list, () => sounds.Position > 0);

        // Another playlist stops this one.
        sounds.Follow([Sound("other", 1.0)]);
        Assert.Null(sounds.Current);
        Assert.Null(sounds.ProblemOf(noise));
    }

    private StoreSounds Sounds()
    {
        var files = new StoreMediaFiles(Path.Combine(_root, "media"), (url, file, most, _) =>
        {
            string name = Path.GetFileNameWithoutExtension(url.AbsolutePath);
            _downloads.AddOrUpdate(name, 1, (_, count) => count + 1);
            byte[] bytes = name switch
            {
                "theme" => AudioClipTests.Wav(1f),
                "hit" => AudioClipTests.Wav(0.25f),
                "noise" => "not a sound at all"u8.ToArray(),
                _ => throw new SiteException($"{name}.wav could not be downloaded: 404 Not Found."),
            };
            Assert.Equal(StoreSounds.MostBytes, most);
            File.WriteAllBytes(file, bytes);
            return Task.CompletedTask;
        });
        return new StoreSounds(new Immediately(_world), () => files);
    }

    private static StoreMedia Sound(string name, double seconds) =>
        new(name, StoreMediaKind.Sound, new Uri($"https://media.test/{name}.wav?signed=1"), null, name, null, null, seconds, [10, 200, 90], 100);

    /// <summary>Follows the playlist a frame at a time until <paramref name="done"/>, as the Package Manager does.</summary>
    private void Until(StoreSounds sounds, IReadOnlyList<StoreMedia> list, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            Frames(sounds, list, 1);
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    private void Frames(StoreSounds sounds, IReadOnlyList<StoreMedia> list, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            sounds.Follow(list);
            _world.RunBevyFrame();
            _world.Tick();
        }
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
