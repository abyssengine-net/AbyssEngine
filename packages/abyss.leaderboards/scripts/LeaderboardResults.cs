namespace Abyss.Leaderboards;

/// <summary>Whose scores <see cref="PlayerLeaderboards.Load"/> loads.</summary>
public enum LeaderboardScope
{
    /// <summary>The best scores of all, from the first rank down.</summary>
    Top,

    /// <summary>The scores around the player's own, the player in the middle; the top of the leaderboard where the player has no score.</summary>
    AroundPlayer,

    /// <summary>The scores of the player's friends and the player, ranked among them.</summary>
    Friends,
}

/// <summary>
/// Which scores <see cref="PlayerLeaderboards.Load"/> loads, by when they were made: Google Play Games and Game
/// Center keep today's and this week's apart from every score, each player's best of each.
/// </summary>
public enum LeaderboardSpan
{
    /// <summary>Every score, whenever it was made: each player's best.</summary>
    AllTime,

    /// <summary>This week's: Google Play Games' weekly scores, which it starts again each week, and Game Center's of the past week.</summary>
    ThisWeek,

    /// <summary>Today's: Google Play Games' daily scores, which it starts again each day, and Game Center's of the past 24 hours.</summary>
    Today,
}

/// <summary>A player's score on a leaderboard, as <see cref="PlayerLeaderboards.Load"/> loaded it.</summary>
/// <param name="Rank">Its place, from 1 for the best: on the whole leaderboard, or among the friends where <see cref="LeaderboardScope.Friends"/> were loaded.</param>
/// <param name="Name">The name the player who made it has on the service, as others see it.</param>
/// <param name="Score">The score.</param>
/// <param name="IsPlayer">Whether it is the score of the player playing the game.</param>
public sealed record LeaderboardEntry(int Rank, string Name, long Score, bool IsPlayer);

/// <summary>What kind of thing kept a leaderboard's scores from being loaded.</summary>
public enum LeaderboardError
{
    /// <summary>No leaderboard service runs where the game does: no service's package in the game is for this platform.</summary>
    NoService,

    /// <summary>The leaderboard isn't in Project Settings > Leaderboards with an ID, or the service doesn't have it.</summary>
    UnknownLeaderboard,

    /// <summary>The service can't be reached now: no network, or its app isn't running. Trying again later can work.</summary>
    NotConnected,

    /// <summary>The player isn't signed in to the service, which signs them in itself, as Google Play Games and Game Center do: loading again once they are can work.</summary>
    NotSignedIn,

    /// <summary>The player didn't let the game see their friends list, which the service asked them for as <see cref="LeaderboardScope.Friends"/> were loaded.</summary>
    FriendsNotShared,

    /// <summary>The service keeps no such scores, as Steam keeps no daily or weekly ones.</summary>
    Unsupported,

    /// <summary>Something else; the message says what.</summary>
    Other,
}

/// <summary>Why a leaderboard's scores could not be loaded.</summary>
/// <param name="Error">What kind of failure it was.</param>
/// <param name="Message">What happened, for the log rather than the player: in English, as the service said it.</param>
public sealed record LeaderboardFailure(LeaderboardError Error, string Message)
{
    /// <summary>Whether loading again later can work, as the service says: by default where it couldn't be reached.</summary>
    public bool CanRetry { get; init; } = Error is LeaderboardError.NotConnected;

    /// <summary>The kind and what happened.</summary>
    public override string ToString() => $"{Error}: {Message}";
}

/// <summary>What <see cref="PlayerLeaderboards.Load"/> loaded: the scores, or why there are none.</summary>
/// <param name="Entries">The scores, best first; none where loading failed.</param>
/// <param name="Player">The player's own score, ranked as <paramref name="Entries"/> are, whether or not it is among them; null where the player has none.</param>
/// <param name="Total">How many scores there are in all: on the whole leaderboard, or among the friends; null where the service doesn't say.</param>
/// <param name="Failure">Why the scores couldn't be loaded; null where they were.</param>
public sealed record LeaderboardResult(
    IReadOnlyList<LeaderboardEntry> Entries,
    LeaderboardEntry? Player = null,
    int? Total = null,
    LeaderboardFailure? Failure = null)
{
    /// <summary>A result with no scores, for <paramref name="failure"/>.</summary>
    /// <param name="failure">Why there are none.</param>
    public static LeaderboardResult Failed(LeaderboardFailure failure) => new([], null, null, failure);
}
