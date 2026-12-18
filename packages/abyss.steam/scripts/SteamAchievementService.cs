using Abyss.Achievements;

namespace Abyss.Steam;

/// <summary>
/// Steam as the service that keeps the game's achievements: each by its API Name in Steamworks, its ID unless
/// Project Settings > Steam gives it another, and its steps in the stat listed there. It runs where the game connected to Steam.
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
