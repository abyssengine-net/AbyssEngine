using Abyss.Achievements;

namespace Abyss.Steam;

/// <summary>
/// Steam as the service that keeps the game's achievements: each by its ID, as its API Name in Steamworks,
/// and its steps in the stat Project Settings > Steam counts them in. It runs where the game connected to Steam.
/// </summary>
internal sealed class SteamAchievementService(Steam steam) : IAchievementService
{
    /// <inheritdoc/>
    public string Name => "Steam";

    /// <inheritdoc/>
    public bool RunsHere => steam.Connected;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => steam.IsUnlocked(achievement);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement) => steam.Unlock(achievement);

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps) => steam.SetProgress(achievement, steps);
}
