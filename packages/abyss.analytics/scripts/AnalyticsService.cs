namespace Abyss.Analytics;

/// <summary>
/// An analytics service the game's events are sent to, such as GameAnalytics: what a service's
/// package gives <see cref="Analytics.AddService"/> as its plugin builds.
/// </summary>
/// <remarks>
/// <para>
/// Analytics decides what is sent, and when: nothing before the player's consent allows it, nothing
/// from Play in the editor unless Project Settings says so, and a session from the game's start to
/// its end, or until it has been in the background for 20 seconds. A service only sends.
/// </para>
/// <para>
/// Its members are called one at a time, mostly on the engine thread, and none may wait: a service
/// keeps what it is given and sends it on threads of its own, keeping what it could not send for the
/// next time the game runs.
/// </para>
/// </remarks>
public interface IAnalyticsService
{
    /// <summary>What it is called, in the log: <c>GameAnalytics</c>.</summary>
    string Name { get; }

    /// <summary>Whether it sends from where the game runs: false where it has no way to, or is not set up for this platform.</summary>
    bool RunsHere { get; }

    /// <summary>
    /// A session started: the first thing a service is told, once the player's consent allows sending,
    /// and again each time the game comes back from a long time in the background.
    /// </summary>
    /// <param name="session">The session.</param>
    void SessionStarted(AnalyticsSession session);

    /// <summary>
    /// A session ended: as the game stops, after a long time in the background, or as the game
    /// starts again after it was ended without a word - the system stopped it, or it crashed - with the
    /// last time it was seen playing. A service may be told of a session it was never told started.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="length">How long the game was played in it, time in the background left out.</param>
    /// <param name="ended">When it ended.</param>
    void SessionEnded(AnalyticsSession session, TimeSpan length, DateTimeOffset ended);

    /// <summary>An event the game sent, in the session it was sent in.</summary>
    /// <param name="sent">The event.</param>
    void Record(AnalyticsRecord sent);

    /// <summary>Sends what it keeps now, without waiting: the game is going to the background, or stopping.</summary>
    void Flush();

    /// <summary>
    /// Forgets the player: what it keeps unsent, and anything of its own it knows them by. The player
    /// refused their consent; nothing more is sent unless it is given again.
    /// </summary>
    void Forget();
}

/// <summary>One session of play: from the game's start, or its coming back after a long time in the background, to its end.</summary>
/// <param name="Id">The session's own id.</param>
/// <param name="Number">Which session of the player's on this device it is, from 1.</param>
/// <param name="Started">When it started.</param>
/// <param name="Player">The player's id: random, made on this device as their consent was first given, and forgotten if they refuse it.</param>
public sealed record AnalyticsSession(Guid Id, int Number, DateTimeOffset Started, Guid Player);

/// <summary>An event the game sent, as a service is given it.</summary>
/// <param name="Name">What it is sent as: <c>level_complete</c>.</param>
/// <param name="Fields">Its fields, in the order it wrote them.</param>
/// <param name="Sent">When the game sent it.</param>
/// <param name="Session">The session it was sent in.</param>
/// <param name="Event">The event itself, so a service can tell one of the standard events, such as <see cref="LevelCompleted"/>, and send it as its own kind.</param>
public sealed record AnalyticsRecord(string Name, IReadOnlyList<AnalyticsField> Fields, DateTimeOffset Sent, AnalyticsSession Session, IAnalyticsEvent Event);
