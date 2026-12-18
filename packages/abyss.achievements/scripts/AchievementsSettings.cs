using Abyss.Core;

namespace Abyss.Achievements;

/// <summary>
/// An achievement of Project Settings > Achievements as code names it: <c>Achievements.FirstWin</c>, one of
/// the keys the game's build makes of the list, named by each achievement's <see cref="AchievementDefinition.Name"/>.
/// </summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct AchievementKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>
/// The game's achievements, Project Settings > Achievements: each named for code, known to the services that
/// keep them by its ID unless a service gives it another, and counted in steps where it has any. Kept in <c>settings/achievements.json</c>,
/// which a built game carries.
/// </summary>
/// <remarks>
/// Nothing here belongs to one service. A service's own package keeps what only it needs on a page of its
/// own, such as the stat Steam counts an achievement's steps in, and the ID it knows an achievement by where
/// that isn't its <see cref="AchievementDefinition.Id"/>, as where the service makes its IDs itself.
/// </remarks>
[ProjectSettings("Achievements")]
public sealed partial class AchievementsSettings
{
    /// <summary>The achievements, each a key of <c>Achievements</c> in the game's code.</summary>
    [Keys("Achievements", typeof(AchievementKey))]
    [Tooltip("The game's achievements: each a key of Achievements in your code, known to the services by its ID.")]
    public List<AchievementDefinition> Achievements { get; set; } = [];

    /// <summary>The achievement named <paramref name="achievement"/>, or null where none is.</summary>
    public AchievementDefinition? Of(AchievementKey achievement) =>
        Achievements.FirstOrDefault(defined => string.Equals(defined.Name, achievement.Name, StringComparison.Ordinal));
}

/// <summary>An achievement of the game, as Project Settings > Achievements lists it.</summary>
public sealed partial class AchievementDefinition
{
    /// <summary>What code calls it: <c>FirstWin</c>, for <c>Achievements.FirstWin</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: FirstWin is Achievements.FirstWin.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>What the services know it by, such as its API Name in Steamworks, <c>ACH_WIN_ONE_GAME</c>, unless a service's own page gives it another.</summary>
    [Required]
    [Unique]
    [Tooltip("What the services know it by, such as its API Name in Steamworks, ACH_WIN_ONE_GAME. A service's own page can give it another.")]
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// How many steps it takes, which <see cref="PlayerAchievements.SetProgress"/> counts, and the last of which
    /// unlocks it: 100, for 100 coins found. Zero for one <see cref="PlayerAchievements.Unlock"/> unlocks at once.
    /// </summary>
    [Range(0, 1000000000)]
    [Tooltip("How many steps it takes, such as 100 coins found: SetProgress counts them, and the last unlocks it. 0 for one Unlock unlocks at once.")]
    public int Steps { get; set; }
}
