using System.Diagnostics;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A game played with the project's add-ons, as the editor's Play has them: as a new player, none
/// attached, so what only one holds is found by no address, identity, label or path until the game
/// downloads it, which takes as long as its size at the speed given, and attaches it from the
/// project; every one attached; and none once Play stops.
/// </summary>
public sealed class AddOnPlayTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("9c2e4a6b8d0f4e1a3c5b7d9f1e3a5c70"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-add-on-play-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AddOnPlayTests()
    {
        Directory.CreateDirectory(Assets);
        foreach ((string path, AssetAddress address) in new[]
        {
            ("levels/gallery.scene", new AssetAddress("gallery", ["level"], "Levels")),
            ("levels/hall.scene", new AssetAddress("levels/hall.scene", null, "Levels")),
            ("menu.scene", new AssetAddress("menu", ["level"], AssetAddress.DefaultGroup)),
        })
        {
            string full = Path.Combine(Assets, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = Path.GetFileNameWithoutExtension(path) } } }));
            AssetDatabase.Open(Assets).SetAddress(path, address);
        }
    }

    private string Assets => Path.Combine(_game, "assets");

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
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    /// <summary>
    /// Played as a new player, the add-on is listed, not attached, and the list read at once: what it
    /// holds is found by no address - one that is its path included - identity or label, a load of it
    /// says which add-on, and a scene of it loaded by its path fails, naming it, while the main
    /// group's is found. Downloaded, it takes as long as its size at the speed, and once attached is
    /// found, a second download ending at once; removed, it is not found again.
    /// </summary>
    [Fact]
    public void PlayedAsANewPlayerAnAddOnIsFoundOnlyOnceDownloaded()
    {
        World world = Playing();
        AssetGuid gallery = world.SceneLoader.Database.IdOf("levels/gallery.scene");
        world.SimulateAddOns(Project(world, 2000), attached: false, bytesPerSecond: 4000);
        AddOn levels = Assert.Single(world.AddOns.AddOns);
        Assert.Equal(("Levels", "levels.abypack", Game), (levels.Name, levels.File, world.AddOns.Game));
        Assert.False(world.IsAttached(levels));
        Assert.True(Wait(world, world.Downloads.Checked));
        Assert.Equal(2000, world.Downloads.SizeToDownload([levels]));

        LogReader reader = LogReader.FromNow();
        Assert.Null(world.Addressed("gallery"));
        Assert.Null(world.PathOf(gallery));
        Assert.Equal("levels.abypack/levels/gallery.scene", world.PathOf(new SceneAddress("gallery", gallery.ToString())));
        Assert.Equal("levels.abypack/levels/hall.scene", world.PathByAddress("levels/hall.scene"));
        Assert.Equal(["menu.scene"], world.Labeled("level"));
        Assert.Equal("menu.scene", world.Addressed("menu"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message == "'gallery' is in the add-on Levels, levels.abypack, which is not attached: the game attaches it once it has it");

        reader = LogReader.FromNow();
        SceneId hall = world.SceneLoader.Load("levels/hall.scene", SceneMode.Additive);
        Until(world, hall, SceneState.None);
        SceneId byKey = world.SceneLoader.Load(new SceneAddress("gallery", gallery.ToString()), SceneMode.Additive);
        Until(world, byKey, SceneState.None);
        said.Clear();
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Error && entry.Message == "levels/hall.scene could not be loaded: it is in the add-on Levels, levels.abypack, which is not attached");
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Error && entry.Message == "levels.abypack/levels/gallery.scene could not be loaded: it is in the add-on Levels, levels.abypack, which is not attached");

        // An image of it loaded by its own path is looked for in the add-on's file, where nothing is.
        reader = LogReader.FromNow();
        Assert.Equal("levels.abypack/levels/sky.png", world.PathOf(world.LoadImage("levels/sky.png")));
        Assert.Equal("levels.abypack/levels/sky.png", world.Reachable("levels.abypack/levels/sky.png"));
        Assert.Equal("menu.scene", world.Reachable("menu.scene"));
        said.Clear();
        reader.Read(said);
        Assert.Single(said, entry => entry.Severity == LogSeverity.Warning && entry.Message == "'levels/sky.png' is in the add-on Levels, levels.abypack, which is not attached: the game attaches it once it has it");

        var clock = Stopwatch.StartNew();
        AddOnDownload download = world.Downloads.Download(levels);
        Assert.Same(download, world.Downloads.Download(levels));
        Assert.Equal(AddOnDownloadState.Downloading, download.State);
        Assert.Equal(AddOnDownloadState.Attached, Wait(world, download.Ended));
        Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(0.45), $"it took {clock.Elapsed}");
        Assert.Equal((1f, 2000L, null), (download.Progress, download.Received, download.Problem));
        Assert.True(world.IsAttached(levels));
        Assert.Empty(world.Downloads.Updates);
        Assert.Equal(0, world.Downloads.SizeToDownload([levels]));
        Assert.Equal("levels/gallery.scene", world.Addressed("gallery"));
        Assert.Equal("levels/gallery.scene", world.PathOf(gallery));
        Assert.Equal(["levels/gallery.scene", "menu.scene"], world.Labeled("level").Order(StringComparer.Ordinal));
        Assert.Equal("levels/sky.png", world.PathOf(world.LoadImage("levels/sky.png")));
        SceneId shown = world.SceneLoader.Load("levels/hall.scene", SceneMode.Additive);
        Until(world, shown, SceneState.Active);
        Assert.Equal(AddOnDownloadState.Attached, world.Downloads.Download(levels).State);

        Assert.True(world.Downloads.Remove(levels));
        Assert.False(world.IsAttached(levels));
        Assert.Null(world.Addressed("gallery"));
        Assert.False(world.Downloads.Remove(levels));
    }

    /// <summary>
    /// A download played as fast as it can attaches the add-on at the next step; one canceled ends
    /// so, attaching nothing; with every add-on attached, each is found and a download ends at once;
    /// and once Play stops, the game has no add-on, finds every file, and its check ends false.
    /// </summary>
    [Fact]
    public void AttachedAtOnceCancelledAndStopped()
    {
        World world = Playing();
        world.SimulateAddOns(Project(world, 2000), attached: false, bytesPerSecond: 0);
        AddOn levels = world.AddOns.AddOns[0];
        AddOnDownload fast = world.Downloads.Download(levels);
        world.StepAsync(1f / 60f);
        Assert.Equal(AddOnDownloadState.Attached, fast.State);

        world.SimulateAddOns(Project(world, 2000), attached: false, bytesPerSecond: 10);
        AddOnDownload slow = world.Downloads.Download(levels);
        Assert.NotSame(fast, slow);
        world.StepAsync(1f / 60f);
        Assert.Equal(AddOnDownloadState.Downloading, slow.State);
        slow.Cancel();
        Assert.Equal(AddOnDownloadState.Cancelled, Wait(world, slow.Ended));
        Assert.False(world.IsAttached(levels));
        Assert.Null(world.Addressed("gallery"));

        world.SimulateAddOns(Project(world, 2000), attached: true, bytesPerSecond: 10);
        Assert.True(world.IsAttached(world.AddOns.AddOns[0]));
        Assert.Equal("levels/gallery.scene", world.Addressed("gallery"));
        Assert.Equal(AddOnDownloadState.Attached, world.Downloads.Download(world.AddOns.AddOns[0]).State);
        Assert.Equal(0, world.Downloads.SizeToDownload(world.AddOns.AddOns));
        Assert.True(Wait(world, world.Downloads.Checked));

        world.SimulateAddOns(Project(world, 2000), attached: false, bytesPerSecond: 10);
        world.SimulateAddOns(null, attached: false, bytesPerSecond: 0);
        Assert.Empty(world.AddOns.AddOns);
        Assert.Equal("levels/gallery.scene", world.Addressed("gallery"));
        Assert.Equal("levels/hall.scene", world.PathByAddress("levels/hall.scene"));
        Assert.False(Wait(world, world.Downloads.Checked));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.SimulateAddOns(null, attached: false, bytesPerSecond: -1));
    }

    /// <summary>A game playing from the project's folders, as the editor plays it.</summary>
    private World Playing()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        world.SceneLoader.Database = AssetDatabase.Open(Assets);
        _worlds.Add(world);
        return world;
    }

    /// <summary>The project's add-ons as the editor's Play makes them: the Levels group, its scenes its catalog, of <paramref name="size"/> bytes.</summary>
    private static AddOnList Project(World world, long size) =>
        new(Game, [new AddOn("Levels", "levels.abypack", size, string.Empty) { Catalog = AssetCatalog.Of(world.SceneLoader.Database, ["levels/gallery.scene", "levels/hall.scene", "levels/sky.png"]) }]);

    /// <summary>What a task gives once it ends, the world's async code stepped meanwhile as a game's frames step it.</summary>
    private static T Wait<T>(World world, Task<T> task)
    {
        var clock = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it did not end in 20 s");
            world.StepAsync(1f / 60f);
            Thread.Sleep(2);
        }

        world.StepAsync(1f / 60f);
        return task.Result;
    }

    /// <summary>Steps the loader until the scene is in <paramref name="wanted"/>, waiting for its file as a frame would.</summary>
    private static void Until(World world, SceneId scene, SceneState wanted)
    {
        // By the clock rather than a count of steps: the scene's file is read on the engine's IO
        // threads, which take longer while every other test runs beside them, and a step with
        // nothing else to do is over in microseconds.
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            world.SceneLoader.Step();
            if (world.SceneLoader.StateOf(scene) == wanted)
            {
                return;
            }

            Thread.Sleep(0);
        }

        Assert.Fail($"the scene never came to {wanted}: it is {world.SceneLoader.StateOf(scene)}");
    }
}
