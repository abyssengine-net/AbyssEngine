using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GameCenter;

/// <summary>What the package asks of GameKit: the package's Swift on an iPhone or an iPad (<c>GameCenterKit</c>), a stand-in in its tests.</summary>
internal interface IGameCenter
{
    /// <summary>
    /// Sets GameKit's sign-in handler, which signs the player in, showing GameKit's sign-in over the game where it
    /// needs them, and tells <paramref name="center"/> each time it has or hasn't.
    /// </summary>
    void Authenticate(GameCenter center);

    /// <summary>Every achievement App Store Connect has for the game, with how far the player is in each.</summary>
    Task<List<GameCenterProgress>> Achievements();

    /// <summary>Reports how far the player is in each of <paramref name="reports"/>, which Game Center keeps where it is further than its own.</summary>
    Task Report(List<GameCenterProgress> reports);

    /// <summary>Submits a score to the leaderboard of an ID for the player signed in, which Game Center keeps where it beats their best.</summary>
    Task SubmitScore(string id, long score);

    /// <summary>
    /// Loads <paramref name="count"/> scores, at most 100, of the leaderboard of an ID from the rank <paramref name="from"/>:
    /// those of a time span (<see cref="GameCenter.Today"/>, <see cref="GameCenter.Week"/> or
    /// <see cref="GameCenter.AllTime"/>), the friends' or everyone's; GameKit asks the player to share their friends
    /// list first where they haven't said whether they do.
    /// </summary>
    Task<GameCenterScores> Scores(string id, int span, bool friends, int from, int count);

    /// <summary>Opens Game Center's own screen of the leaderboard of an ID, its time span's scores first; of every leaderboard where the ID is empty.</summary>
    Task Show(string id, int span);
}

/// <summary>How far the player is in an achievement, as Game Center keeps it and the package's Swift answers.</summary>
/// <param name="Id">Its achievement ID in App Store Connect.</param>
/// <param name="Percent">How far, a whole percent: 100 completes it.</param>
internal sealed record GameCenterProgress(string Id, int Percent);

/// <summary>A leaderboard's scores as GameKit loaded them, as the package's Swift answers.</summary>
/// <param name="Entries">The scores, as Game Center ranks them.</param>
/// <param name="Player">The player's own score, ranked on the leaderboard; null where they have none.</param>
/// <param name="Total">How many scores the leaderboard has of the span and the players asked for.</param>
/// <param name="Problem">
/// Why none were loaded, where GameKit said one the package knows: <c>unknown</c>, no leaderboard of the ID;
/// <c>recurring</c>, a time span asked of a recurring leaderboard; <c>friends</c>, the friends list not shared;
/// <c>network</c>, Game Center not reached; <c>signin</c>, the player not signed in. Empty where they were.
/// </param>
/// <param name="Message">What GameKit said of the problem.</param>
internal sealed record GameCenterScores(List<GameCenterScore> Entries, GameCenterScore? Player, long Total, string Problem, string Message);

/// <summary>A player's score on a leaderboard, as GameKit loaded it.</summary>
/// <param name="Rank">Its rank on the leaderboard, from 1 for the best.</param>
/// <param name="Name">The name the player shows others on Game Center.</param>
/// <param name="Score">The score.</param>
/// <param name="IsPlayer">Whether it is the score of the player signed in.</param>
internal sealed record GameCenterScore(long Rank, string Name, long Score, bool IsPlayer);

/// <summary>
/// Game Center as it keeps the game's achievements and leaderboards: each by its ID in App Store Connect, its
/// ID unless Project Settings > Game Center gives it another, on an iPhone or an iPad, once GameKit has signed
/// the player in, and for achievements loaded theirs.
/// </summary>
/// <remarks>
/// <para>
/// GameKit signs the player in as the game starts, and again each time the game comes back to the front,
/// telling the package each time. Until it has, and has loaded how far the player is in each achievement,
/// what the game unlocks and counts waits, and is sent then. Another player signed in has theirs loaded.
/// </para>
/// <para>
/// Game Center keeps a whole percent of each achievement, not steps: <see cref="SetProgress"/> reports the
/// steps counted as a percent of the achievement's Steps, rounded down, so only its last step completes it.
/// What Game Center didn't keep, as the device was offline, is sent again as GameKit signs the player in
/// again. An ID App Store Connect doesn't have is said once in the log.
/// </para>
/// <para>
/// A score submitted before the player is signed in waits, only the best of each leaderboard, and is sent then;
/// one Game Center didn't keep waits for the next sign-in in the same way. GameKit loads at most 100 scores at
/// a time, from a rank: around the player, it is asked for the top first, which says the player's rank, then
/// for the scores around it. Friends' scores are ranked among the friends as the package reads them, as Apple
/// doesn't say how it ranks them. A load made as GameKit signs the player in waits for its answer.
/// </para>
/// </remarks>
internal sealed class GameCenter
{
    /// <summary>The past 24 hours' scores (<c>GKLeaderboard.TimeScope.today</c>).</summary>
    internal const int Today = 0;

    /// <summary>The past week's scores (<c>GKLeaderboard.TimeScope.week</c>).</summary>
    internal const int Week = 1;

    /// <summary>Every score (<c>GKLeaderboard.TimeScope.allTime</c>).</summary>
    internal const int AllTime = 2;

    /// <summary>The most scores GameKit loads at a time (<c>GKLeaderboard.loadEntries(for:timeScope:range:)</c>).</summary>
    internal const int Page = 100;

    private const string Source = "game center";

    private readonly IGameCenter _center;
    private readonly GameCenterSettings _settings;
    private readonly AchievementsSettings _achievements;

    // Every achievement App Store Connect has for the game, by ID, with the percent Game Center keeps of it.
    private readonly Dictionary<string, int> _known = new(StringComparer.Ordinal);

    // What the game reported that Game Center doesn't keep yet: before the load, in flight, or not kept.
    private readonly Dictionary<string, int> _waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    // The best score waiting of each leaderboard, by its ID in App Store Connect: before the player is signed
    // in, or not kept by Game Center.
    private readonly Dictionary<string, (LeaderboardDefinition Board, long Score)> _scores = new(StringComparer.Ordinal);

    // Settled once GameKit's sign-in handler has first said whether the player is signed in, which a load waits for.
    private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The player signed in, by GameKit's ID for them in this game, and the one whose achievements are loaded.
    private string? _player;
    private string? _loadedFor;
    private bool _loading;

    /// <param name="center">GameKit.</param>
    /// <param name="settings">Project Settings > Game Center.</param>
    /// <param name="achievements">Project Settings > Achievements.</param>
    /// <param name="runsHere">Whether the game runs on iOS, where Game Center does.</param>
    internal GameCenter(IGameCenter center, GameCenterSettings settings, AchievementsSettings achievements, bool runsHere)
    {
        _center = center;
        _settings = settings;
        _achievements = achievements;
        RunsHere = runsHere;
    }

    /// <summary>Whether the game runs where Game Center does: on iOS.</summary>
    internal bool RunsHere { get; }

    /// <summary>Whether GameKit has signed the player in and loaded how far they are in each achievement.</summary>
    internal bool Loaded { get; private set; }

    /// <summary>Has GameKit sign the player in: as the game starts, once.</summary>
    internal void Start()
    {
        if (RunsHere)
        {
            _center.Authenticate(this);
        }
    }

    /// <summary>
    /// What GameKit's sign-in handler said, as the game starts and each time it comes back to the front: a player
    /// signed in, whose achievements are loaded where they aren't, and what Game Center doesn't keep yet sent,
    /// scores among it; or none, and why where GameKit says.
    /// </summary>
    /// <param name="player">GameKit's ID for the player signed in, in this game; null where none is.</param>
    /// <param name="failure">GameKit's words for why none is; null where it gave none.</param>
    internal Task Authenticated(string? player, string? failure)
    {
        _player = player;
        _answered.TrySetResult();
        if (player is null)
        {
            const string Waits = "the player isn't signed in to Game Center, so the game's achievements and scores wait until they are";
            Say(LogSeverity.Info, failure is null ? Waits : $"{Waits}: {failure}");
            return Task.CompletedTask;
        }

        List<(string Id, LeaderboardDefinition Board, long Score)> waiting = [.. _scores.Select(pair => (pair.Key, pair.Value.Board, pair.Value.Score))];
        _scores.Clear();
        foreach ((string id, LeaderboardDefinition board, long score) in waiting)
        {
            _ = Send(id, board, score);
        }

        if (Loaded && _loadedFor != player)
        {
            // Another player, as the game was behind: what the game does waits for their achievements.
            Loaded = false;
            _known.Clear();
        }

        return Load();
    }

    /// <summary>Whether the player has <paramref name="achievement"/>, as Game Center has it or the game completed it.</summary>
    internal bool IsUnlocked(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        return RunsHere && id.Length > 0 && PercentOf(id) >= 100;
    }

    /// <summary>Completes <paramref name="achievement"/>, reported as 100 percent; one completed before the player's achievements are loaded waits for them.</summary>
    internal void Unlock(AchievementDefinition achievement) => Send(achievement, 100);

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/>, reported as a whole percent of its Steps,
    /// rounded down. Nothing where Game Center has it as far already; one counted before the player's
    /// achievements are loaded waits for them.
    /// </summary>
    internal void SetProgress(AchievementDefinition achievement, int steps)
    {
        if (achievement.Steps > 0)
        {
            Send(achievement, (int)(Math.Clamp(steps, 0, achievement.Steps) * 100L / achievement.Steps));
        }
    }

    private void Send(AchievementDefinition achievement, int percent)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || percent <= PercentOf(id))
        {
            return;
        }

        if (Loaded && !_known.ContainsKey(id))
        {
            Unknown(achievement, id);
            return;
        }

        _waiting[id] = percent;
        if (Loaded && _player is not null)
        {
            _ = Report([new GameCenterProgress(id, percent)]);
        }
    }

    /// <summary>
    /// Submits <paramref name="score"/> to <paramref name="board"/> by its leaderboard ID in App Store Connect; before
    /// the player is signed in, it waits, where it beats the score waiting there.
    /// </summary>
    internal void Submit(LeaderboardDefinition board, long score)
    {
        string id = _settings.IdOf(board);
        if (!RunsHere || id.Length == 0)
        {
            return;
        }

        if (_player is null)
        {
            Wait(id, board, score);
        }
        else
        {
            _ = Send(id, board, score);
        }
    }

    /// <summary>
    /// Loads at most <paramref name="count"/> scores of <paramref name="board"/> by its leaderboard ID in App Store
    /// Connect, once GameKit has said whether the player is signed in; what fails is answered as the result's failure.
    /// </summary>
    internal async Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping)
    {
        string id = _settings.IdOf(board);
        if (!RunsHere)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.NoService, "Game Center keeps the game's leaderboards on iOS alone."));
        }

        await _answered.Task.WaitAsync(stopping);
        if (_player is null)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.NotSignedIn, "The player isn't signed in to Game Center, which signs them in as the game starts and again as it comes back to the front: load again once they are."));
        }

        GameCenterScores scores;
        try
        {
            // Friends ranked among themselves, so all of them that a load holds, the player among them.
            bool friends = scope == LeaderboardScope.Friends;
            scores = await _center.Scores(id, SpanOf(span), friends, 1, friends ? Page : count).WaitAsync(stopping);
            if (scope == LeaderboardScope.AroundPlayer && scores.Problem.Length == 0 && Own(scores) is { } own
                && First(own.Rank, count, scores.Total) is var first and > 1)
            {
                // The top said the player's rank: the scores around it, which start below the first.
                scores = await _center.Scores(id, SpanOf(span), false, first, count).WaitAsync(stopping);
            }
        }
        catch (SwiftException failed)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.Other, $"Game Center could not load leaderboard {id}: {failed.Message}"));
        }

        switch (scores.Problem)
        {
            case "unknown":
                return LeaderboardResult.Failed(new(LeaderboardError.UnknownLeaderboard, $"Leaderboards.{board.Name} is {id} on Game Center, which App Store Connect has no leaderboard of for the game."));
            case "recurring":
                return LeaderboardResult.Failed(new(LeaderboardError.Unsupported, $"Leaderboard {id} is recurring in App Store Connect, so its scores are those of its current occurrence, not of {span}: load LeaderboardSpan.AllTime."));
            case "friends":
                return LeaderboardResult.Failed(new(LeaderboardError.FriendsNotShared, "The player didn't let the game see their friends on Game Center."));
            case "network":
                return LeaderboardResult.Failed(new(LeaderboardError.NotConnected, $"Game Center could not be reached to load leaderboard {id}: {scores.Message}"));
            case "signin":
                return LeaderboardResult.Failed(new(LeaderboardError.NotSignedIn, $"Game Center says the player isn't signed in: {scores.Message}"));
        }

        List<GameCenterScore> rows = [.. scores.Entries.OrderBy(row => row.Rank)];
        CheckOrder(board, id, rows);
        if (scope == LeaderboardScope.Friends)
        {
            return Friends(board, rows, Own(scores), count, scores.Total);
        }

        GameCenterScore? player = rows.Find(row => row.IsPlayer) ?? Own(scores);
        return new LeaderboardResult(
            [.. rows.Take(count).Select(row => Entry(row, Ranked(row.Rank)))],
            player is null ? null : Entry(player, Ranked(player.Rank)),
            Ranked(scores.Total));
    }

    /// <summary>Opens Game Center's own screen of <paramref name="board"/>, or of every leaderboard where it is null; the log says why where it can't.</summary>
    internal async Task Show(LeaderboardDefinition? board, LeaderboardSpan span)
    {
        string id = board is null ? string.Empty : _settings.IdOf(board);
        if (_player is null)
        {
            Say(LogSeverity.Warning, "the player isn't signed in to Game Center, so its leaderboards can't be shown");
            return;
        }

        try
        {
            await _center.Show(id, SpanOf(span));
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not show {(board is null ? "the game's leaderboards" : $"leaderboard {id}")}: {failed.Message}");
        }
    }

    private static int SpanOf(LeaderboardSpan span) => span switch
    {
        LeaderboardSpan.Today => Today,
        LeaderboardSpan.ThisWeek => Week,
        _ => AllTime,
    };

    /// <summary>The first rank of <paramref name="count"/> around <paramref name="rank"/>, in the middle but where that runs past either end of <paramref name="total"/>.</summary>
    private static int First(long rank, int count, long total) =>
        (int)Math.Clamp(rank - ((count - 1) / 2), 1, Math.Max(1, Math.Min(total, int.MaxValue) - count + 1));

    private static int Ranked(long rank) => (int)Math.Clamp(rank, 0, int.MaxValue);

    /// <summary>
    /// The player's own score as GameKit loaded it; null where they have none. GameKit answers the local player's
    /// entry even then, ranked 0 with a score of 0 (<c>GKLeaderboard.loadEntries(for:timeScope:range:)</c>), which is
    /// no score to show.
    /// </summary>
    private static GameCenterScore? Own(GameCenterScores scores) => scores.Player is { Rank: > 0 } ranked ? ranked : null;

    private static LeaderboardEntry Entry(GameCenterScore row, int rank) => new(rank, row.Name, row.Score, row.IsPlayer);

    /// <summary>
    /// The friends' scores ranked among them from 1, the player among them: where GameKit's friends leave the
    /// player out, their own score goes after every friend's as good or better.
    /// </summary>
    private static LeaderboardResult Friends(LeaderboardDefinition board, List<GameCenterScore> rows, GameCenterScore? own, int count, long total)
    {
        if (own is not null && !rows.Exists(row => row.IsPlayer))
        {
            int after = rows.FindLastIndex(row => !board.IsBetter(own.Score, row.Score));
            rows.Insert(after + 1, own);
        }

        int place = rows.FindIndex(row => row.IsPlayer);
        return new LeaderboardResult(
            [.. rows.Take(count).Select((row, index) => Entry(row, index + 1))],
            place < 0 ? null : Entry(rows[place], place + 1),
            Math.Max(Ranked(total), rows.Count));
    }

    /// <summary>
    /// Says once where Game Center ranks <paramref name="board"/>'s scores the other way round from Project Settings
    /// > Leaderboards, as GameKit doesn't say a leaderboard's order: a better score ranked after a worse one.
    /// </summary>
    private void CheckOrder(LeaderboardDefinition board, string id, List<GameCenterScore> rows)
    {
        for (int at = 1; at < rows.Count; at++)
        {
            if (rows[at].Score == rows[at - 1].Score)
            {
                continue;
            }

            if (board.IsBetter(rows[at].Score, rows[at - 1].Score))
            {
                Say(LogSeverity.Warning, $"Leaderboards.{board.Name} is {(board.Order == LeaderboardOrder.LowerIsBetter ? "Lower Is Better" : "Higher Is Better")} in Project Settings > Leaderboards, but App Store Connect ranks the {(board.Order == LeaderboardOrder.LowerIsBetter ? "largest" : "smallest")} score first on leaderboard {id}: make the two the same");
            }

            return;
        }
    }

    /// <summary>Submits a score, which waits for the next sign-in where Game Center didn't keep it.</summary>
    private async Task Send(string id, LeaderboardDefinition board, long score)
    {
        try
        {
            await _center.SubmitScore(id, score);
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not keep a score of leaderboard {id}, so it is sent again as the game comes back to the front: {failed.Message}");
            Wait(id, board, score);
        }
    }

    /// <summary>Has <paramref name="score"/> wait to be sent, where it beats the score of <paramref name="board"/> waiting already.</summary>
    private void Wait(string id, LeaderboardDefinition board, long score)
    {
        if (!_scores.TryGetValue(id, out (LeaderboardDefinition Board, long Score) waiting) || board.IsBetter(score, waiting.Score))
        {
            _scores[id] = (board, score);
        }
    }

    /// <summary>
    /// Loads how far the player signed in is in each achievement, checks the lists against them, and reports in
    /// one call what Game Center doesn't keep yet. Nothing while it is loading, nor once theirs are loaded with
    /// nothing to report.
    /// </summary>
    private async Task Load()
    {
        if (!RunsHere || _loading || _player is not { } player || (Loaded && _waiting.Count == 0))
        {
            return;
        }

        _loading = true;
        List<GameCenterProgress> loaded;
        try
        {
            loaded = await _center.Achievements();
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not load the player's achievements, so they wait until the game comes back to the front: {failed.Message}");
            return;
        }
        finally
        {
            _loading = false;
        }

        if (_player != player)
        {
            // Another player signed in as these loaded, or none is: theirs, where one is.
            await Load();
            return;
        }

        _known.Clear();
        foreach (GameCenterProgress progress in loaded)
        {
            _known[progress.Id] = progress.Percent;
        }

        if (_loadedFor != player)
        {
            Log.Write(LogSeverity.Info, Source, $"Game Center has the game's {loaded.Count} achievements, and how far the player is in each");
        }

        _loadedFor = player;
        Loaded = true;

        List<GameCenterProgress> reports = [];
        foreach (AchievementDefinition achievement in _achievements.Achievements)
        {
            string id = _settings.IdOf(achievement);
            if (id.Length == 0)
            {
                continue;
            }

            if (!_known.TryGetValue(id, out int kept))
            {
                Unknown(achievement, id);
                _waiting.Remove(id);
            }
            else if (_waiting.TryGetValue(id, out int percent))
            {
                if (percent > kept)
                {
                    reports.Add(new GameCenterProgress(id, percent));
                }
                else
                {
                    _waiting.Remove(id);
                }
            }
        }

        await Report(reports);
    }

    /// <summary>Reports <paramref name="reports"/>, which wait no longer once Game Center keeps them; what it doesn't is sent again as GameKit signs the player in again.</summary>
    private async Task Report(List<GameCenterProgress> reports)
    {
        if (reports.Count == 0)
        {
            return;
        }

        try
        {
            await _center.Report(reports);
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not keep how far the player is in the game's achievements, so it is sent again as the game comes back to the front: {failed.Message}");
            return;
        }

        foreach (GameCenterProgress report in reports)
        {
            _known[report.Id] = Math.Max(report.Percent, _known.GetValueOrDefault(report.Id));

            // A further percent reported while this one was sent still waits for its own.
            if (_waiting.TryGetValue(report.Id, out int percent) && percent <= report.Percent)
            {
                _waiting.Remove(report.Id);
            }
        }
    }

    /// <summary>How far the player is in the achievement <paramref name="id"/>: as Game Center keeps it, or as the game reported since.</summary>
    private int PercentOf(string id) => Math.Max(_known.GetValueOrDefault(id), _waiting.GetValueOrDefault(id));

    private void Unknown(AchievementDefinition achievement, string id) =>
        Say(LogSeverity.Warning, $"Achievements.{achievement.Name} is {id} on Game Center, which App Store Connect has no achievement of for the game");

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }
}

/// <summary>Game Center as the service that keeps the game's achievements, on iOS.</summary>
internal sealed class GameCenterAchievementService(GameCenter center) : IAchievementService
{
    /// <inheritdoc/>
    public string Name => "Game Center";

    /// <inheritdoc/>
    public bool RunsHere => center.RunsHere;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => center.IsUnlocked(achievement);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement) => center.Unlock(achievement);

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps) => center.SetProgress(achievement, steps);
}

/// <summary>Game Center as the service that keeps the game's leaderboards, on iOS, with a leaderboard screen of its own.</summary>
internal sealed class GameCenterLeaderboardService(GameCenter center) : ILeaderboardService
{
    /// <inheritdoc/>
    public string Name => "Game Center";

    /// <inheritdoc/>
    public bool RunsHere => center.RunsHere;

    /// <inheritdoc/>
    public bool CanShow => center.RunsHere;

    /// <inheritdoc/>
    public void Submit(LeaderboardDefinition board, long score) => center.Submit(board, score);

    /// <inheritdoc/>
    public Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping) =>
        center.Load(board, scope, count, span, stopping);

    /// <inheritdoc/>
    public void Show(LeaderboardDefinition? board, LeaderboardSpan span) => _ = center.Show(board, span);
}
