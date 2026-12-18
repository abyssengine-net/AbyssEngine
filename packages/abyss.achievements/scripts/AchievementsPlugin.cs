using Abyss.Achievements;
using Abyss.Core;

// The package's C#, as plugins of every game that has it, built before the game's own.
[assembly: AbyssPlugin<AchievementsPlugin>]
[assembly: AbyssPlugin<TestAchievementsPlugin>]

namespace Abyss.Achievements;

/// <summary>
/// Achievements as a plugin: the <see cref="PlayerAchievements"/> service, made each time the game plays from
/// Project Settings > Achievements, and its service picked as the game starts - Test Achievements in the
/// editor, else the first a service's package added that runs where the game does.
/// </summary>
/// <remarks>
/// It is built before the plugins of the packages that need it, a service's, and before the game's own, so
/// each finds it as it builds: a service's package to add its service, the game to unlock what it unlocks
/// as it starts. Its <see cref="BeforeFirstScene"/> runs before theirs too, so the service is picked by the
/// time the game's own runs.
/// </remarks>
public sealed class AchievementsPlugin : IPlugin
{
    private PlayerAchievements? _achievements;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var achievements = new PlayerAchievements(world.Settings<AchievementsSettings>());
        if (world.Services.TryGet(out PlayerAchievements? _))
        {
            world.Services.Remove<PlayerAchievements>();
        }

        world.Services.Add(achievements);
        _achievements = achievements;
    }

    /// <summary>Picks the service, once every plugin has built and given the services it has.</summary>
    /// <param name="start">The game starting.</param>
    public Task BeforeFirstScene(GameStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        World world = start.World;
        IAchievementService? test = world.Services.TryGet(out TestAchievements? kept) ? kept : null;
        _achievements?.Start(world.Application.InEditor, test);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The editor's Test Achievements, which keep the game's achievements as it plays there, and its window,
/// Window > Achievements > Test Achievements: each achievement, unlocked or not, locked again to try it once more.
/// </summary>
/// <remarks>
/// Built as the editor opens the game, and kept while it plays, so what it keeps, in the project's cache,
/// outlives each Play.
/// </remarks>
[EditorOnly]
public sealed class TestAchievementsPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var test = new TestAchievements(() => FileIn(world), () => SettingsOf(world));
        if (world.Services.TryGet(out TestAchievements? _))
        {
            world.Services.Remove<TestAchievements>();
        }

        world.Services.Add(test);
        schedule.EditorWindow(TestAchievements.WindowPath, (ui, _) => TestAchievementsWindow.Draw(ui, test));
    }

    /// <summary>Its file: in the cache of the project whose assets the world reads; none before one is open.</summary>
    private static string? FileIn(World world) =>
        world.SceneLoader.Database.Root is { Length: > 0 } assets
        && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(assets))) is { Length: > 0 } project
            ? Path.Combine(project, ModelImporter.CacheFolder, TestAchievements.FileName)
            : null;

    private static AchievementsSettings? SettingsOf(World world)
    {
        try
        {
            return world.Settings<AchievementsSettings>();
        }
        catch (InvalidOperationException)
        {
            // Not registered yet, as the game's scripts load.
            return null;
        }
    }
}
