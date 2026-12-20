using Abyss.Core;
using Abyss.Leaderboards;

// The package's C#, as plugins of every game that has it, built before the game's own.
[assembly: AbyssPlugin<LeaderboardsPlugin>]
[assembly: AbyssPlugin<TestLeaderboardsPlugin>]

namespace Abyss.Leaderboards;

/// <summary>
/// Leaderboards as a plugin: the <see cref="PlayerLeaderboards"/> service, made each time the game plays from
/// Project Settings > Leaderboards, and its service picked as the game starts - Test Leaderboards in the editor,
/// else the first a service's package added that runs where the game does.
/// </summary>
/// <remarks>
/// It is built before the plugins of the packages that need it, a service's, and before the game's own, so each
/// finds it as it builds: a service's package to add its service, the game to submit what it submits as it starts.
/// Its <see cref="BeforeFirstScene"/> runs before theirs too, so the service is picked by the time the game's own runs.
/// </remarks>
public sealed class LeaderboardsPlugin : IPlugin
{
    private PlayerLeaderboards? _leaderboards;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var leaderboards = new PlayerLeaderboards(world.Settings<LeaderboardsSettings>());
        if (world.Services.TryGet(out PlayerLeaderboards? _))
        {
            world.Services.Remove<PlayerLeaderboards>();
        }

        world.Services.Add(leaderboards);
        _leaderboards = leaderboards;
    }

    /// <summary>Picks the service, once every plugin has built and given the services it has.</summary>
    /// <param name="start">The game starting.</param>
    public Task BeforeFirstScene(GameStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        World world = start.World;
        ILeaderboardService? test = world.Services.TryGet(out TestLeaderboards? kept) ? kept : null;
        _leaderboards?.Start(world.Application.InEditor, test, start.Stopping);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The editor's Test Leaderboards, which keep the game's leaderboards as it plays there, and its window,
/// Window > Leaderboards > Test Leaderboards: the player's best on each leaderboard, reset to try it once more.
/// </summary>
/// <remarks>
/// Built as the editor opens the game, and kept while it plays, so what it keeps, in the project's cache, outlives
/// each Play.
/// </remarks>
[EditorOnly]
public sealed class TestLeaderboardsPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var test = new TestLeaderboards(() => FileIn(world), () => SettingsOf(world), () => world.ShowEditorWindow(typeof(TestLeaderboardsPlugin), TestLeaderboards.WindowPath));
        if (world.Services.TryGet(out TestLeaderboards? _))
        {
            world.Services.Remove<TestLeaderboards>();
        }

        world.Services.Add(test);
        schedule.EditorWindow(TestLeaderboards.WindowPath, (ui, _) => TestLeaderboardsWindow.Draw(ui, test));
    }

    /// <summary>Its file: in the cache of the project whose assets the world reads; none before one is open.</summary>
    private static string? FileIn(World world) =>
        world.SceneLoader.Database.Root is { Length: > 0 } assets
        && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(assets))) is { Length: > 0 } project
            ? Path.Combine(project, ModelImporter.CacheFolder, TestLeaderboards.FileName)
            : null;

    private static LeaderboardsSettings? SettingsOf(World world)
    {
        try
        {
            return world.Settings<LeaderboardsSettings>();
        }
        catch (InvalidOperationException)
        {
            // Not registered yet, as the game's scripts load.
            return null;
        }
    }
}
