using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GooglePlayGames;

/// <summary>
/// Google Play Games as a plugin: added to Achievements as a service of a game built for Android, which asks
/// Play Games for the player's achievements as the game starts, and as it comes back to the front until it
/// has them. In the editor, Test Achievements keeps them.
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
        world.Services.Get<PlayerAchievements>().AddService(new GooglePlayGamesAchievementService(games));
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
