namespace Abyss.Leaderboards;

/// <summary>
/// A service that keeps the game's leaderboards, such as Steam: what a service's package gives
/// <see cref="PlayerLeaderboards.AddService"/> as its plugin builds.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PlayerLeaderboards"/> decides what is sent: only a score better than every other the game submitted
/// to its leaderboard as it runs, and of what the game submitted before the service was picked, the best, as soon
/// as it is. A service keeps the player's best on its own side too, so a score no better than one kept there from
/// an earlier run changes nothing, and sends on its own when it can: one that may only send so often holds the best
/// waiting score of each leaderboard until it may.
/// </para>
/// <para>
/// Its members are called on the engine thread, one at a time, and none may wait; the task <see cref="Load"/>
/// returns may finish on any thread.
/// </para>
/// </remarks>
public interface ILeaderboardService
{
    /// <summary>What it is called, in the log: <c>Steam</c>.</summary>
    string Name { get; }

    /// <summary>Whether it keeps leaderboards where the game runs, as the game starts: false where it has no way to, such as Steam not running.</summary>
    bool RunsHere { get; }

    /// <summary>Whether it has a leaderboard screen of its own, which <see cref="Show"/> opens: Google Play Games and Game Center do, Steam doesn't.</summary>
    bool CanShow { get; }

    /// <summary>Submits <paramref name="score"/> as the player's on <paramref name="board"/>, kept where it beats the player's best there.</summary>
    /// <param name="board">The leaderboard, as Project Settings > Leaderboards lists it.</param>
    /// <param name="score">The score.</param>
    void Submit(LeaderboardDefinition board, long score);

    /// <summary>
    /// Loads at most <paramref name="count"/> scores of <paramref name="board"/>, best first, ranked as
    /// <paramref name="scope"/> says, with the player's own; a failure is answered as the result's
    /// <see cref="LeaderboardResult.Failure"/>, not thrown.
    /// </summary>
    /// <param name="board">The leaderboard, as Project Settings > Leaderboards lists it.</param>
    /// <param name="scope">Whose scores: the top ones, the ones around the player's, or the friends'.</param>
    /// <param name="count">The most scores to load, from 1 to <see cref="PlayerLeaderboards.MostEntries"/>.</param>
    /// <param name="span">Which scores, by when they were made: <see cref="LeaderboardError.Unsupported"/> where the service keeps no such ones.</param>
    /// <param name="stopping">Cancelled as the game stops, when what is being loaded is let go of.</param>
    Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping);

    /// <summary>Opens its own leaderboard screen over the game, where it <see cref="CanShow"/>: of <paramref name="board"/>, or of every leaderboard where it is null.</summary>
    /// <param name="board">The leaderboard, as Project Settings > Leaderboards lists it; null for all of them.</param>
    /// <param name="span">Which of <paramref name="board"/>'s scores it shows first, by when they were made.</param>
    void Show(LeaderboardDefinition? board, LeaderboardSpan span);
}
