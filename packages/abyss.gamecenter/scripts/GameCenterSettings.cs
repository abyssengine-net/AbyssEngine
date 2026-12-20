using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GameCenter;

/// <summary>
/// The game in Game Center, Project Settings > Game Center: the ID App Store Connect has for each achievement
/// and leaderboard, where it isn't its own, and why the game asks to see the player's friends. Kept in
/// <c>settings/game-center.json</c>, which a built game carries.
/// </summary>
/// <remarks>
/// The achievements and leaderboards themselves are Project Settings > Achievements' and Leaderboards', which
/// Game Center keeps by each one's ID unless <see cref="Achievements"/> or <see cref="Leaderboards"/> gives it
/// another: one App Store Connect has already, such as <c>net.example.game.first_win</c>, or one a group shares
/// across games, <c>grp.first_win</c>.
/// </remarks>
[ProjectSettings("Game Center")]
public sealed partial class GameCenterSettings
{
    /// <summary>The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.</summary>
    [Tooltip("The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID.")]
    public List<GameCenterAchievement> Achievements { get; set; } = [];

    /// <summary>The leaderboard ID App Store Connect has for a leaderboard, where it isn't the leaderboard's ID; one not listed is known by its ID.</summary>
    [Tooltip("The leaderboard ID App Store Connect has for a leaderboard, where it isn't the leaderboard's ID.")]
    public List<GameCenterLeaderboard> Leaderboards { get; set; } = [];

    /// <summary>
    /// Why the game asks to see the player's Game Center friends, which iOS shows as it asks, as friends' scores
    /// are loaded the first time: the app's <c>NSGKFriendListUsageDescription</c>.
    /// </summary>
    [Required]
    [Tooltip("Why the game asks to see the player's friends, which iOS shows as it asks.")]
    public string FriendsReason { get; set; } = "Your friends' scores are shown on the game's leaderboards.";

    /// <summary>What Game Center knows <paramref name="achievement"/> by: the ID <see cref="Achievements"/> gives it, or its own.</summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    public string IdOf(AchievementDefinition achievement)
    {
        ArgumentNullException.ThrowIfNull(achievement);
        return Achievements.FirstOrDefault(listed => string.Equals(listed.Achievement.Name, achievement.Name, StringComparison.Ordinal)) is { Id.Length: > 0 } listed
            ? listed.Id
            : achievement.Id;
    }

    /// <summary>What Game Center knows <paramref name="leaderboard"/> by: the ID <see cref="Leaderboards"/> gives it, or its own.</summary>
    /// <param name="leaderboard">The leaderboard, as Project Settings > Leaderboards lists it.</param>
    public string IdOf(LeaderboardDefinition leaderboard)
    {
        ArgumentNullException.ThrowIfNull(leaderboard);
        return Leaderboards.FirstOrDefault(listed => string.Equals(listed.Leaderboard.Name, leaderboard.Name, StringComparison.Ordinal)) is { Id.Length: > 0 } listed
            ? listed.Id
            : leaderboard.Id;
    }
}

/// <summary>An achievement of Project Settings > Achievements by its achievement ID in App Store Connect.</summary>
public sealed partial class GameCenterAchievement
{
    /// <summary>The achievement.</summary>
    [Unique]
    [Tooltip("The achievement, one of Achievements.")]
    public AchievementKey Achievement { get; set; }

    /// <summary>Its achievement ID in App Store Connect: <c>net.example.game.first_win</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("Its achievement ID in App Store Connect's Game Center, net.example.game.first_win.")]
    public string Id { get; set; } = string.Empty;
}

/// <summary>A leaderboard of Project Settings > Leaderboards by its leaderboard ID in App Store Connect.</summary>
public sealed partial class GameCenterLeaderboard
{
    /// <summary>The leaderboard.</summary>
    [Unique]
    [Tooltip("The leaderboard, one of Leaderboards.")]
    public LeaderboardKey Leaderboard { get; set; }

    /// <summary>Its leaderboard ID in App Store Connect: <c>net.example.game.high_score</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("Its leaderboard ID in App Store Connect's Game Center, net.example.game.high_score.")]
    public string Id { get; set; } = string.Empty;
}
