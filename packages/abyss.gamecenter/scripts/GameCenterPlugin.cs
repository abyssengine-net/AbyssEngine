using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GameCenter;

/// <summary>
/// Game Center as a plugin: added to Achievements as a service of a game built for iOS, which has GameKit sign
/// the player in as the game starts. In the editor, Test Achievements keeps them.
/// </summary>
public sealed partial class GameCenterPlugin : IPlugin
{
    private readonly IGameCenter _center;
    private readonly bool _runsHere;

    /// <summary>Game Center through <paramref name="center"/>, on iOS where <paramref name="runsHere"/>: a test's stand-in.</summary>
    internal GameCenterPlugin(IGameCenter center, bool runsHere)
    {
        _center = center;
        _runsHere = runsHere;
    }

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        var center = new GameCenter(_center, world.Settings<GameCenterSettings>(), world.Settings<AchievementsSettings>(), _runsHere && !world.Application.InEditor);
        world.Services.Get<PlayerAchievements>().AddService(new GameCenterAchievementService(center));
        if (!center.RunsHere)
        {
            return;
        }

        // As early as the game can, as Apple asks: GameKit's answer arrives on a frame after.
        center.Start();
    }
}
