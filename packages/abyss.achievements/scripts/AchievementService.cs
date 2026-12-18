namespace Abyss.Achievements;

/// <summary>
/// A service that keeps the player's achievements, such as Steam: what a service's package gives
/// <see cref="PlayerAchievements.AddService"/> as its plugin builds.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PlayerAchievements"/> decides what is sent: each achievement unlocked once, each count of
/// steps once, nothing of an achievement the service says the player has, and what the game did before
/// the service was picked as soon as it is. A service only keeps what it is told, and sends it on its own
/// when it can: one that has not yet loaded the player's achievements waits for them.
/// </para>
/// <para>Its members are called on the engine thread, one at a time, and none may wait.</para>
/// </remarks>
public interface IAchievementService
{
    /// <summary>What it is called, in the log: <c>Steam</c>.</summary>
    string Name { get; }

    /// <summary>Whether it keeps achievements where the game runs, as the game starts: false where it has no way to, such as Steam not running.</summary>
    bool RunsHere { get; }

    /// <summary>Whether the player has <paramref name="achievement"/>, as far as the service knows: false before it has loaded the player's.</summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    bool IsUnlocked(AchievementDefinition achievement);

    /// <summary>Unlocks <paramref name="achievement"/> for the player, showing the service's own popup where it has one.</summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    void Unlock(AchievementDefinition achievement);

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/>'s <see cref="AchievementDefinition.Steps"/>,
    /// up to all of them, after which it is told to <see cref="Unlock"/> it too. Keeps the count where the
    /// service counts steps, and does nothing where it does not.
    /// </summary>
    /// <param name="achievement">The achievement, as Project Settings > Achievements lists it.</param>
    /// <param name="steps">How many of its steps the player has taken.</param>
    void SetProgress(AchievementDefinition achievement, int steps);
}
