using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GameCenter;

/// <summary>
/// The game in Game Center, Project Settings > Game Center: the achievement ID App Store Connect has for each
/// achievement, where it isn't the achievement's own. Kept in <c>settings/game-center.json</c>, which a built
/// game carries.
/// </summary>
/// <remarks>
/// The achievements themselves are Project Settings > Achievements', which Game Center keeps by each one's ID
/// unless <see cref="Achievements"/> gives it another: one App Store Connect has already, such as
/// <c>net.example.game.first_win</c>, or one an achievement group shares across games, <c>grp.first_win</c>.
/// </remarks>
[ProjectSettings("Game Center")]
public sealed partial class GameCenterSettings
{
    /// <summary>The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.</summary>
    [Tooltip("The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID.")]
    public List<GameCenterAchievement> Achievements { get; set; } = [];

    /// <summary>What Game Center knows <paramref name="achievement"/> by: the ID <see cref="Achievements"/> gives it, or its own.</summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    public string IdOf(AchievementDefinition achievement)
    {
        ArgumentNullException.ThrowIfNull(achievement);
        return Achievements.FirstOrDefault(listed => string.Equals(listed.Achievement.Name, achievement.Name, StringComparison.Ordinal)) is { Id.Length: > 0 } listed
            ? listed.Id
            : achievement.Id;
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
