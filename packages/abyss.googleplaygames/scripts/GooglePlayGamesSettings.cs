using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GooglePlayGames;

/// <summary>
/// The game in Google Play Games Services, Project Settings > Google Play Games: its project ID, and the ID
/// Play Console made for each achievement and leaderboard. Kept in <c>settings/google-play-games.json</c>,
/// which a built game carries.
/// </summary>
/// <remarks>
/// The achievements and leaderboards themselves are Project Settings > Achievements' and Leaderboards', which
/// Play Games keeps by each one's ID unless <see cref="Achievements"/> or <see cref="Leaderboards"/> gives it
/// another: Play Console makes their IDs itself, such as <c>CgkI0vPx1tUWEAIQAQ</c>.
/// </remarks>
[ProjectSettings("Google Play Games")]
public sealed partial class GooglePlayGamesSettings
{
    /// <summary>
    /// The game's project ID in Play Console, under its name on the Play Games Services > Configuration page:
    /// <c>1234567890</c>. A build for Android puts it in the app's manifest.
    /// </summary>
    [Tooltip("The game's project ID, under its name on Play Console's Play Games Services > Configuration page.")]
    public string ProjectId { get; set; } = string.Empty;

    /// <summary>The ID Play Console made for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.</summary>
    [Tooltip("The ID Play Console made for an achievement, where it isn't the achievement's ID.")]
    public List<GooglePlayGamesAchievement> Achievements { get; set; } = [];

    /// <summary>The ID Play Console made for a leaderboard, where it isn't the leaderboard's ID; one not listed is known by its ID.</summary>
    [Tooltip("The ID Play Console made for a leaderboard, where it isn't the leaderboard's ID.")]
    public List<GooglePlayGamesLeaderboard> Leaderboards { get; set; } = [];

    /// <summary>What Play Games knows <paramref name="achievement"/> by: the ID <see cref="Achievements"/> gives it, or its own.</summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    public string IdOf(AchievementDefinition achievement)
    {
        ArgumentNullException.ThrowIfNull(achievement);
        return Achievements.FirstOrDefault(listed => string.Equals(listed.Achievement.Name, achievement.Name, StringComparison.Ordinal)) is { Id.Length: > 0 } listed
            ? listed.Id
            : achievement.Id;
    }

    /// <summary>What Play Games knows <paramref name="leaderboard"/> by: the ID <see cref="Leaderboards"/> gives it, or its own.</summary>
    /// <param name="leaderboard">The leaderboard, as Project Settings > Leaderboards lists it.</param>
    public string IdOf(LeaderboardDefinition leaderboard)
    {
        ArgumentNullException.ThrowIfNull(leaderboard);
        return Leaderboards.FirstOrDefault(listed => string.Equals(listed.Leaderboard.Name, leaderboard.Name, StringComparison.Ordinal)) is { Id.Length: > 0 } listed
            ? listed.Id
            : leaderboard.Id;
    }
}

/// <summary>An achievement of Project Settings > Achievements by the ID Play Console made for it.</summary>
public sealed partial class GooglePlayGamesAchievement
{
    /// <summary>The achievement.</summary>
    [Unique]
    [Tooltip("The achievement, one of Achievements.")]
    public AchievementKey Achievement { get; set; }

    /// <summary>Its ID in Play Console: <c>CgkI0vPx1tUWEAIQAQ</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("Its ID in Play Console's Achievements, CgkI0vPx1tUWEAIQAQ.")]
    public string Id { get; set; } = string.Empty;
}

/// <summary>A leaderboard of Project Settings > Leaderboards by the ID Play Console made for it.</summary>
public sealed partial class GooglePlayGamesLeaderboard
{
    /// <summary>The leaderboard.</summary>
    [Unique]
    [Tooltip("The leaderboard, one of Leaderboards.")]
    public LeaderboardKey Leaderboard { get; set; }

    /// <summary>Its ID in Play Console: <c>CgkI0vPx1tUWEAIQAg</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("Its ID in Play Console's Leaderboards, CgkI0vPx1tUWEAIQAg.")]
    public string Id { get; set; } = string.Empty;
}

/// <summary>Checks Project Settings > Google Play Games: a project ID of digits.</summary>
internal sealed class GooglePlayGamesRules : SettingsRules<GooglePlayGamesSettings>
{
    /// <inheritdoc/>
    public override void Check(GooglePlayGamesSettings settings, SettingsProblems problems)
    {
        if (settings.ProjectId.Length == 0)
        {
            problems.Add(settings, nameof(GooglePlayGamesSettings.ProjectId), "Play Console gives each game's Play Games Services a project ID, which a build for Android needs.");
        }
        else if (!settings.ProjectId.All(char.IsAsciiDigit))
        {
            problems.Add(settings, nameof(GooglePlayGamesSettings.ProjectId), "A project ID is digits alone, such as 1234567890.");
        }
    }
}
