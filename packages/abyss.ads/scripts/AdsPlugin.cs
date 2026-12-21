using Abyss.Ads;
using Abyss.Core;
using Abyss.Native;

// The package's C#, as plugins of every game that has it, built before the game's own.
[assembly: AbyssPlugin<AdsPlugin>]
[assembly: AbyssPlugin<TestAdsPlugin>]

namespace Abyss.Ads;

/// <summary>
/// Ads as a plugin: the <see cref="Ads"/> service, made each time the game plays from Project
/// Settings > Ads, and its network picked as the game starts - Test Ads in the editor, else the one a
/// network's package added for where the game runs.
/// </summary>
/// <remarks>
/// It is built before the plugins of the packages that need it, a network's, and before the game's own,
/// so each finds the service as it builds: a network's package to add its network, the game to show a
/// banner from its start. Its <see cref="BeforeFirstScene"/> runs before theirs too, so the network is
/// picked by the time the game's own runs.
/// </remarks>
public sealed class AdsPlugin : IPlugin
{
    private Ads? _ads;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var ads = new Ads(world.Settings<AdsSettings>(), new WorldHost(world));
        if (world.Services.TryGet(out Ads? _))
        {
            world.Services.Remove<Ads>();
        }

        world.Services.Add(ads);
        _ads = ads;
    }

    /// <summary>
    /// Picks the network, once every plugin has built and given the networks it has, and starts it:
    /// ads loaded, and consent asked where Project Settings > Ads says so. The game's start doesn't
    /// wait for the network.
    /// </summary>
    /// <param name="start">The game starting.</param>
    public Task BeforeFirstScene(GameStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (_ads is not { } ads)
        {
            return Task.CompletedTask;
        }

        // Not a flow: flows start only once every plugin's BeforeFirstScene is over, the game's own
        // included, which would wait forever on a call it made to Ads.
        World world = start.World;
        IAdNetwork? test = world.Services.TryGet(out TestAds? kept) ? kept : null;
        _ = ads.Start(ads.Pick(world.Application.InEditor, test), start.Stopping);
        return Task.CompletedTask;
    }

    /// <summary>The game's clock and sound, as Ads waits by and mutes them.</summary>
    private sealed class WorldHost(World world) : IAdsHost
    {
        public DateTimeOffset Now => DateTimeOffset.UtcNow;

        public bool Muted
        {
            get
            {
                try
                {
                    return world.Audio.IsMuted;
                }
                catch (Exception failed) when (failed is AbyssException or ObjectDisposedException)
                {
                    return false;
                }
            }

            set
            {
                try
                {
                    world.Audio.SetMuted(value);
                }
                catch (Exception failed) when (failed is AbyssException or ObjectDisposedException)
                {
                    // A world with no sound, or one gone as the game stopped, has none to mute.
                }
            }
        }

        public Task Wait(TimeSpan time, CancellationToken stopping) => Task.Delay(time, stopping);

        public void Cover(SafeArea covered)
        {
            try
            {
                world.Display.SetCovered("ads", covered);
            }
            catch (Exception failed) when (failed is AbyssException or ObjectDisposedException)
            {
                // A world gone as the game stopped has no screen to keep clear.
            }
        }
    }
}

/// <summary>
/// The editor's Test Ads, which the game's ads come from as it plays there: its window, Window > Ads >
/// Test Ads, what it is set to and the answers to what it shows; and its drawing over the Game view, a
/// stand-in for each ad shown.
/// </summary>
/// <remarks>
/// Built as the editor opens the game, and kept while it plays, so what it is set to, kept in the
/// project's cache, outlives each Play.
/// </remarks>
[EditorOnly]
public sealed class TestAdsPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var test = new TestAds(() => FileIn(world), () => world.ShowEditorWindow(typeof(TestAdsPlugin), TestAds.WindowPath));
        if (world.Services.TryGet(out TestAds? _))
        {
            world.Services.Remove<TestAds>();
        }

        world.Services.Add(test);
        schedule.EditorWindow(TestAds.WindowPath, (ui, _) => TestAdsWindow.Draw(ui, test));
        // Inside the device's safe area, as a phone places a banner: the game's own grows by the
        // banner, which would push it up by itself.
        schedule.GameViewOverlay((ui, drawn) => TestAdsOverlay.Draw(ui, test, drawn.Display.DeviceSafeArea));
    }

    /// <summary>Its file: in the cache of the project whose assets the world reads; none before one is open.</summary>
    private static string? FileIn(World world) =>
        world.SceneLoader.Database.Root is { Length: > 0 } assets
        && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(assets))) is { Length: > 0 } project
            ? Path.Combine(project, ModelImporter.CacheFolder, TestAds.FileName)
            : null;
}
