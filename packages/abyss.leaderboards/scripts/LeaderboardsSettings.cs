using Abyss.Core;

namespace Abyss.Leaderboards;

/// <summary>
/// A leaderboard of Project Settings > Leaderboards as code names it: <c>Leaderboards.BestTime</c>, one of the
/// keys the game's build makes of the list, named by each leaderboard's <see cref="LeaderboardDefinition.Name"/>.
/// </summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct LeaderboardKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>Which of two scores is the better: the one a leaderboard ranks first.</summary>
public enum LeaderboardOrder
{
    /// <summary>The higher score is the better, as with points.</summary>
    HigherIsBetter,

    /// <summary>The lower score is the better, as with a time.</summary>
    LowerIsBetter,
}

/// <summary>What a leaderboard's scores count, so a service shows them as such: a number, or a time.</summary>
public enum LeaderboardFormat
{
    /// <summary>A number, such as points: 12500.</summary>
    Number,

    /// <summary>A time in whole seconds: 83 is 1:23.</summary>
    Seconds,

    /// <summary>A time in milliseconds: 83456 is 1:23.456.</summary>
    Milliseconds,
}

/// <summary>
/// The game's leaderboards, Project Settings > Leaderboards: each named for code, known to the services that
/// keep it by its ID unless a service gives it another, with which score is the best and what its scores
/// count. Kept in <c>settings/leaderboards.json</c>, which a built game carries.
/// </summary>
/// <remarks>
/// Nothing here belongs to one service. A service's own package keeps what only it needs on a page of its own,
/// such as the ID it knows a leaderboard by where that isn't its <see cref="LeaderboardDefinition.Id"/>, as where
/// the service makes its IDs itself.
/// </remarks>
[ProjectSettings("Leaderboards")]
public sealed partial class LeaderboardsSettings
{
    /// <summary>The leaderboards, each a key of <c>Leaderboards</c> in the game's code.</summary>
    [Keys("Leaderboards", typeof(LeaderboardKey))]
    [Tooltip("The game's leaderboards: each a key of Leaderboards in your code, known to the services by its ID.")]
    public List<LeaderboardDefinition> Leaderboards { get; set; } = [];

    /// <summary>The leaderboard named <paramref name="board"/>, or null where none is.</summary>
    public LeaderboardDefinition? Of(LeaderboardKey board) =>
        Leaderboards.FirstOrDefault(defined => string.Equals(defined.Name, board.Name, StringComparison.Ordinal));
}

/// <summary>A leaderboard of the game, as Project Settings > Leaderboards lists it.</summary>
public sealed partial class LeaderboardDefinition
{
    /// <summary>What code calls it: <c>BestTime</c>, for <c>Leaderboards.BestTime</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: BestTime is Leaderboards.BestTime.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>What the services know it by, such as its name in Steamworks, <c>Best Time</c>, unless a service's own page gives it another.</summary>
    [Required]
    [Unique]
    [Tooltip("What the services know it by, such as its name in Steamworks, Best Time. A service's own page can give it another.")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Which score is the best: the higher, for points, or the lower, for a time.</summary>
    [Tooltip("Which score is the best: Higher Is Better for points, Lower Is Better for a time.")]
    public LeaderboardOrder Order { get; set; }

    /// <summary>What its scores count, so a service shows them as such: a number, or a time in seconds or milliseconds.</summary>
    [Tooltip("What its scores count, so a service shows them as such: a number, or a time in seconds or milliseconds.")]
    public LeaderboardFormat Format { get; set; }

    /// <summary>Whether <paramref name="score"/> is better than <paramref name="other"/>, by its <see cref="Order"/>.</summary>
    /// <param name="score">The score that might be better.</param>
    /// <param name="other">The score it is weighed against, such as the best kept so far.</param>
    public bool IsBetter(long score, long other) => Order == LeaderboardOrder.LowerIsBetter ? score < other : score > other;
}
