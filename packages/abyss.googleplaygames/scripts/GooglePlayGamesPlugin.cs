using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GooglePlayGames;

/// <summary>
/// Google Play Games as a plugin: the world's <see cref="GooglePlayGames"/>, added to Achievements and
/// Leaderboards as a service of a game built for Android, which asks Play Games whether the player is signed in
/// and for their achievements as the game starts, and as it comes back to the front until it has them. In the
/// editor, Test Achievements and Test Leaderboards keep them.
/// </summary>
public sealed partial class GooglePlayGamesPlugin : IPlugin
{
    private readonly IPlayGames _games;
    private readonly bool _runsHere;

    /// <summary>Play Games through <paramref name="games"/>, on Android where <paramref name="runsHere"/>: a test's stand-in.</summary>
    internal GooglePlayGamesPlugin(IPlayGames games, bool runsHere)
    {
        _games = games;
        _runsHere = runsHere;
    }

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        var games = new GooglePlayGames(_games, world.Settings<GooglePlayGamesSettings>(), world.Settings<AchievementsSettings>(), _runsHere && !world.Application.InEditor);

        // Each Play builds the plugin again in the same world: its own Play Games, not the last one's.
        if (world.Services.TryGet(out GooglePlayGames? _))
        {
            world.Services.Remove<GooglePlayGames>();
        }

        world.Services.Add(games);
        world.Services.Get<PlayerAchievements>().AddService(new GooglePlayGamesAchievementService(games));
        world.Services.Get<PlayerLeaderboards>().AddService(new GooglePlayGamesLeaderboardService(games));
        if (!games.RunsHere)
        {
            return;
        }

        // Signed in as the app started, or since, while the game was behind another app.
        schedule.AddFlow("Google Play Games", async flow =>
        {
            await games.Connect();
            while (!games.Loaded)
            {
                await flow.NextFrame();
                await games.Follow(world.Application.InBackground);
            }
        });
    }
}
