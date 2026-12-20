using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GooglePlayGames;

/// <summary>What the package asks of Play Games Services: the package's Java on a phone (<c>PlayGamesServices</c>), a stand-in in its tests.</summary>
internal interface IPlayGames
{
    /// <summary>Whether the player is signed in to Play Games, answered once a sign-in under way as the game starts has ended.</summary>
    Task<bool> SignedIn();

    /// <summary>Shows Play Games' sign-in over the game, answering whether the player is signed in once it closes.</summary>
    Task<bool> SignIn();

    /// <summary>The player's achievements of the game, as Play Games has them.</summary>
    Task<List<PlayAchievement>> Achievements();

    /// <summary>Unlocks a standard achievement by its ID, sent as Play Games syncs.</summary>
    void Unlock(string id);

    /// <summary>Sets an incremental achievement's steps by its ID, where fewer were set; its last step unlocks it.</summary>
    void SetSteps(string id, int steps);

    /// <summary>Submits a score to the leaderboard of an ID, sent as Play Games syncs, which keeps it where it beats the player's best.</summary>
    void SubmitScore(string id, long score);

    /// <summary>
    /// Loads scores of the leaderboard of an ID: those of a time span (<see cref="GooglePlayGames.Daily"/>,
    /// <see cref="GooglePlayGames.Weekly"/> or <see cref="GooglePlayGames.AllTime"/>), the friends' or everyone's,
    /// <paramref name="count"/> from the top, or as many on each side of the player; Play Games asks the player to
    /// share their friends list first where it needs them to.
    /// </summary>
    Task<PlayScores> Scores(string id, int span, bool friends, bool around, int count);

    /// <summary>Opens Play Games' own screen of the leaderboard of an ID, its time span's scores first; of every leaderboard where the ID is empty.</summary>
    Task Show(string id, int span);
}

/// <summary>An achievement of the game as Play Games has it for the player, as the package's Java answers.</summary>
/// <param name="Id">Its ID in Play Console.</param>
/// <param name="Unlocked">Whether the player has it.</param>
/// <param name="Incremental">Whether Play Games counts its steps: incremental, not standard, in Play Console.</param>
/// <param name="TotalSteps">How many steps it takes, where it is incremental.</param>
/// <param name="CurrentSteps">How many of them the player has taken, where it is incremental.</param>
internal sealed record PlayAchievement(string Id, bool Unlocked, bool Incremental, int TotalSteps, int CurrentSteps);

/// <summary>A leaderboard's scores as Play Games loaded them, as the package's Java answers.</summary>
/// <param name="Entries">The scores, as Play Games ranks them, in no order.</param>
/// <param name="Player">The player's own score, ranked on the leaderboard; null where they have none.</param>
/// <param name="Total">How many scores the leaderboard has of the span and collection; -1 where Play Games doesn't say.</param>
/// <param name="LargerIsBetter">Whether Play Console ranks the largest score first.</param>
/// <param name="Problem">
/// Why none were loaded, where Play Games said one the package knows: <c>friends</c>, the friends list not shared;
/// <c>network</c>, Play Games not reached; <c>signin</c>, the player not signed in. Empty where they were.
/// </param>
/// <param name="Message">What Play Games said of the problem.</param>
internal sealed record PlayScores(List<PlayScore> Entries, PlayScore? Player, long Total, bool LargerIsBetter, string Problem, string Message);

/// <summary>A player's score on a leaderboard, as Play Games loaded it.</summary>
/// <param name="Rank">Its rank on the leaderboard, from 1 for the best.</param>
/// <param name="Name">The name the player has on Play Games.</param>
/// <param name="Score">The score.</param>
/// <param name="IsPlayer">Whether it is the score of the player signed in.</param>
internal sealed record PlayScore(long Rank, string Name, long Score, bool IsPlayer);

/// <summary>
/// Google Play Games as the game plays, on Android: whether the player is signed in, and a sign-in the game asks
/// for. The world's service: <c>world.Services.Get&lt;GooglePlayGames&gt;()</c>. The game's achievements are
/// <see cref="PlayerAchievements"/>' and its leaderboards <see cref="PlayerLeaderboards"/>', which Play Games
/// keeps in a build, each by its ID in Play Console: its ID unless Project Settings > Google Play Games gives it
/// another.
/// </summary>
/// <remarks>
/// <para>
/// Play Games signs the player in as the game starts. Until it has, and has loaded the player's achievements,
/// what the game unlocks, counts and submits waits, and is sent then; where the player isn't signed in, it is
/// asked again as the game comes back to the front, as the player may have signed in meanwhile. A player who
/// declined is asked again only by <see cref="SignIn"/>, such as from a button the game shows where
/// <see cref="SignedIn"/> is false.
/// </para>
/// <para>
/// Play Console says whether an achievement is incremental, counting its steps, or standard. An incremental
/// one is unlocked by setting its last step, and an achievement standard there keeps no count. An ID Play
/// Games doesn't have, and steps not as many as Play Console's, are said once in the log.
/// </para>
/// <para>
/// A score submitted before the player is signed in waits, only the best of each leaderboard, and is sent then;
/// Play Games sends it as it syncs, even after the device was offline. Play Games loads 25 scores at a time, so
/// the package loads page after page, and ranks friends' scores among the friends as it reads them, as Play
/// Games doesn't say how it ranks them. A load made as Play Games signs the player in waits for its answer.
/// </para>
/// <para>
/// Where the game runs without Play Games - in the editor, or off Android - <see cref="RunsHere"/> is false,
/// and <see cref="SignIn"/> answers false and asks nothing, so the same code runs everywhere.
/// </para>
/// </remarks>
public sealed class GooglePlayGames
{
    /// <summary>Play Games' daily scores (<c>LeaderboardVariant.TIME_SPAN_DAILY</c>).</summary>
    internal const int Daily = 0;

    /// <summary>Play Games' weekly scores (<c>LeaderboardVariant.TIME_SPAN_WEEKLY</c>).</summary>
    internal const int Weekly = 1;

    /// <summary>Every score (<c>LeaderboardVariant.TIME_SPAN_ALL_TIME</c>).</summary>
    internal const int AllTime = 2;

    private const string Source = "google play games";

    private readonly IPlayGames _games;
    private readonly GooglePlayGamesSettings _settings;
    private readonly AchievementsSettings _achievements;
    private readonly Dictionary<string, PlayAchievement> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _waitingSteps = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    // The best score waiting of each leaderboard, by its ID in Play Console, until the player is signed in.
    private readonly Dictionary<string, (LeaderboardDefinition Board, long Score)> _scores = new(StringComparer.Ordinal);

    // Settled once Play Games has first said whether the player is signed in, which a load waits for.
    private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // What asks Play Games whether the player is signed in and for their achievements, while it runs, which a
    // second ask awaits rather than starting another.
    private Task? _connecting;
    private bool _behind;

    /// <param name="games">Play Games Services.</param>
    /// <param name="settings">Project Settings > Google Play Games.</param>
    /// <param name="achievements">Project Settings > Achievements.</param>
    /// <param name="runsHere">Whether the game runs on Android, where Play Games does.</param>
    internal GooglePlayGames(IPlayGames games, GooglePlayGamesSettings settings, AchievementsSettings achievements, bool runsHere)
    {
        _games = games;
        _settings = settings;
        _achievements = achievements;
        RunsHere = runsHere;
    }

    /// <summary>Whether Play Games runs where the game does: in a build on Android, not in the editor.</summary>
    public bool RunsHere { get; }

    /// <summary>Whether Play Games has signed the player in and loaded their achievements.</summary>
    internal bool Loaded { get; private set; }

    /// <summary>Whether Play Games has said the player is signed in: false until it has, as the game starts, and where they declined.</summary>
    public bool SignedIn { get; private set; }

    /// <summary>
    /// Asks Play Games whether the player is signed in and, once they are, for their achievements, then sends what
    /// waited for them: as the game starts, and as it comes back to the front before they are loaded. While it is
    /// asked already, the ask under way.
    /// </summary>
    internal Task Connect()
    {
        if (!RunsHere || Loaded)
        {
            return Task.CompletedTask;
        }

        // An ask Play Games answered at once has ended as it returns, so only one still running is shared.
        if (_connecting is { IsCompleted: false } running)
        {
            return running;
        }

        return _connecting = Connecting();
    }

    /// <summary>
    /// Shows Play Games' sign-in over the game, where the player isn't signed in, such as after they declined it as
    /// the game started; once they sign in, what waited for them is sent. Answers whether they are signed in.
    /// </summary>
    /// <returns>Whether the player is signed in once Play Games' sign-in closes; false at once where <see cref="RunsHere"/> is false.</returns>
    public async Task<bool> SignIn()
    {
        if (!RunsHere)
        {
            return false;
        }

        // The answer of the ask under way as the game starts, or of a new one: the player may be signed in already.
        await Connect();
        if (SignedIn)
        {
            return true;
        }

        bool signedIn;
        try
        {
            signedIn = await _games.SignIn();
        }
        catch (JavaException failed)
        {
            Log.Write(LogSeverity.Warning, Source, $"Google Play Games could not sign the player in: {failed.Message}");
            return false;
        }

        if (!signedIn)
        {
            Log.Write(LogSeverity.Info, Source, "the player didn't sign in to Google Play Games");
            return false;
        }

        await Connect();
        return SignedIn;
    }

    private async Task Connecting()
    {
        try
        {
            bool signedIn = await _games.SignedIn();
            _answered.TrySetResult();
            if (!signedIn)
            {
                Say(LogSeverity.Info, "the player isn't signed in to Google Play Games, so the game's achievements and scores wait until they are");
                return;
            }

            SignedInNow();
            Load(await _games.Achievements());
        }
        catch (JavaException failed)
        {
            Say(LogSeverity.Warning, $"Google Play Games could not load the player's achievements, so they wait until the game comes back to the front: {failed.Message}");
        }
        finally
        {
            _answered.TrySetResult();
        }
    }

    /// <summary>
    /// Follows the game to the background and back, a frame at a time: coming back to the front before the
    /// player's achievements are loaded, it <see cref="Connect"/>s again, as the player may have signed in
    /// to Play Games meanwhile.
    /// </summary>
    /// <param name="inBackground">Whether the game is in the background this frame.</param>
    internal Task Follow(bool inBackground)
    {
        bool back = _behind && !inBackground;
        _behind = inBackground;
        return back ? Connect() : Task.CompletedTask;
    }

    /// <summary>Whether the player has <paramref name="achievement"/>, as Play Games has loaded it or the game unlocked it.</summary>
    internal bool IsUnlocked(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        return RunsHere && id.Length > 0 && (_waiting.Contains(id) || (_known.TryGetValue(id, out PlayAchievement? known) && known.Unlocked));
    }

    /// <summary>Unlocks <paramref name="achievement"/> by its ID in Play Console; one asked for before the player's achievements are loaded waits for them.</summary>
    internal void Unlock(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || IsUnlocked(achievement))
        {
            return;
        }

        if (!Loaded)
        {
            _waiting.Add(id);
            return;
        }

        if (!_known.TryGetValue(id, out PlayAchievement? known))
        {
            Unknown(achievement, id);
            return;
        }

        if (known.Incremental)
        {
            _games.SetSteps(id, known.TotalSteps);
        }
        else
        {
            _games.Unlock(id);
        }

        _known[id] = known with { Unlocked = true, CurrentSteps = known.TotalSteps };
    }

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/>, where Play Console has it incremental: up
    /// to its steps there. Nothing for one standard there, which keeps no count; one counted before the player's
    /// achievements are loaded waits for them.
    /// </summary>
    internal void SetProgress(AchievementDefinition achievement, int steps)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || IsUnlocked(achievement))
        {
            return;
        }

        if (!Loaded)
        {
            _waitingSteps[id] = steps;
            return;
        }

        if (!_known.TryGetValue(id, out PlayAchievement? known))
        {
            Unknown(achievement, id);
            return;
        }

        int counted = Math.Min(steps, known.TotalSteps);
        if (known.Incremental && counted > known.CurrentSteps)
        {
            _games.SetSteps(id, counted);
            _known[id] = known with { CurrentSteps = counted, Unlocked = counted == known.TotalSteps };
        }
    }

    /// <summary>
    /// Submits <paramref name="score"/> to <paramref name="board"/> by its ID in Play Console; before the player is
    /// signed in, it waits, where it beats the score waiting there.
    /// </summary>
    internal void Submit(LeaderboardDefinition board, long score)
    {
        string id = _settings.IdOf(board);
        if (!RunsHere || id.Length == 0)
        {
            return;
        }

        if (SignedIn)
        {
            _games.SubmitScore(id, score);
        }
        else if (!_scores.TryGetValue(id, out (LeaderboardDefinition Board, long Score) waiting) || board.IsBetter(score, waiting.Score))
        {
            _scores[id] = (board, score);
        }
    }

    /// <summary>
    /// Loads at most <paramref name="count"/> scores of <paramref name="board"/> by its ID in Play Console, once Play
    /// Games has said whether the player is signed in; what fails is answered as the result's failure.
    /// </summary>
    internal async Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping)
    {
        string id = _settings.IdOf(board);
        if (!RunsHere)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.NoService, "Google Play Games runs on Android alone."));
        }

        await _answered.Task.WaitAsync(stopping);
        if (!SignedIn)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.NotSignedIn, "The player isn't signed in to Google Play Games, which signs them in as the game starts and asks again as it comes back to the front: load again once they are."));
        }

        PlayScores scores;
        try
        {
            // Friends ranked among themselves, so all of them that a load holds, the player among them.
            int wanted = scope == LeaderboardScope.Friends ? PlayerLeaderboards.MostEntries : count;
            scores = await _games.Scores(id, SpanOf(span), scope == LeaderboardScope.Friends, scope == LeaderboardScope.AroundPlayer, wanted).WaitAsync(stopping);
        }
        catch (JavaException failed)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.Other, $"Google Play Games could not load leaderboard {id}: {failed.Message}"));
        }

        switch (scores.Problem)
        {
            case "friends":
                return LeaderboardResult.Failed(new(LeaderboardError.FriendsNotShared, "The player didn't let the game see their friends on Google Play Games, which asked them to."));
            case "network":
                return LeaderboardResult.Failed(new(LeaderboardError.NotConnected, $"Google Play Games could not be reached to load leaderboard {id}: {scores.Message}"));
            case "signin":
                return LeaderboardResult.Failed(new(LeaderboardError.NotSignedIn, $"Google Play Games says the player isn't signed in: {scores.Message}"));
        }

        if (scores.LargerIsBetter != (board.Order == LeaderboardOrder.HigherIsBetter))
        {
            Say(LogSeverity.Warning, $"Leaderboards.{board.Name} is {(board.Order == LeaderboardOrder.LowerIsBetter ? "Lower Is Better" : "Higher Is Better")} in Project Settings > Leaderboards, but Play Console ranks the {(scores.LargerIsBetter ? "largest" : "smallest")} score first on leaderboard {id}: make the two the same");
        }

        List<PlayScore> rows = [.. scores.Entries.OrderBy(row => row.Rank)];
        int? total = scores.Total >= 0 ? (int)Math.Min(scores.Total, int.MaxValue) : null;
        if (scope == LeaderboardScope.Friends)
        {
            int place = rows.FindIndex(row => row.IsPlayer);
            return new LeaderboardResult(
                [.. rows.Take(count).Select((row, index) => Entry(row, index + 1))],
                place < 0 ? null : Entry(rows[place], place + 1),
                total ?? rows.Count);
        }

        // Around the player, the player in the middle but where that runs past either end; the top where they have no score.
        int at = scope == LeaderboardScope.AroundPlayer ? rows.FindIndex(row => row.IsPlayer) : -1;
        int first = at < 0 ? 0 : Math.Clamp(at - ((count - 1) / 2), 0, Math.Max(0, rows.Count - count));
        PlayScore? own = rows.Find(row => row.IsPlayer) ?? scores.Player;
        return new LeaderboardResult(
            [.. rows.Skip(first).Take(count).Select(row => Entry(row, Ranked(row.Rank)))],
            own is null ? null : Entry(own, Ranked(own.Rank)),
            total);
    }

    /// <summary>Opens Play Games' own screen of <paramref name="board"/>, or of every leaderboard where it is null; the log says why where it can't.</summary>
    internal async Task Show(LeaderboardDefinition? board, LeaderboardSpan span)
    {
        string id = board is null ? string.Empty : _settings.IdOf(board);
        if (!SignedIn)
        {
            Say(LogSeverity.Warning, "the player isn't signed in to Google Play Games, so its leaderboards can't be shown");
            return;
        }

        try
        {
            await _games.Show(id, SpanOf(span));
        }
        catch (JavaException failed)
        {
            Say(LogSeverity.Warning, $"Google Play Games could not show {(board is null ? "the game's leaderboards" : $"leaderboard {id}")}: {failed.Message}");
        }
    }

    private static int SpanOf(LeaderboardSpan span) => span switch
    {
        LeaderboardSpan.Today => Daily,
        LeaderboardSpan.ThisWeek => Weekly,
        _ => AllTime,
    };

    private static int Ranked(long rank) => (int)Math.Clamp(rank, 0, int.MaxValue);

    private static LeaderboardEntry Entry(PlayScore row, int rank) => new(rank, row.Name, row.Score, row.IsPlayer);

    /// <summary>Play Games has said the player is signed in: the scores that waited for it are sent.</summary>
    private void SignedInNow()
    {
        SignedIn = true;
        foreach ((string id, (_, long score)) in _scores)
        {
            _games.SubmitScore(id, score);
        }

        _scores.Clear();
    }

    /// <summary>The player's achievements, as Play Games loaded them: checked against the lists, and what waited for them sent.</summary>
    private void Load(List<PlayAchievement> loaded)
    {
        _known.Clear();
        foreach (PlayAchievement achievement in loaded)
        {
            _known[achievement.Id] = achievement;
        }

        Loaded = true;
        Log.Write(LogSeverity.Info, Source, $"Google Play Games has the player's {loaded.Count} achievements of the game");
        foreach (AchievementDefinition achievement in _achievements.Achievements)
        {
            string id = _settings.IdOf(achievement);
            if (id.Length == 0)
            {
                continue;
            }

            if (!_known.TryGetValue(id, out PlayAchievement? known))
            {
                Unknown(achievement, id);
                continue;
            }

            if (known.Incremental && achievement.Steps > 0 && achievement.Steps != known.TotalSteps)
            {
                Say(LogSeverity.Warning, $"Achievements.{achievement.Name} takes {achievement.Steps} steps, and {id} {known.TotalSteps} in Play Console, which counts the steps SetProgress gives as its own: give both the same");
            }

            // What the game counted and unlocked as it waited, in the order it would have been sent.
            if (_waitingSteps.Remove(id, out int steps))
            {
                SetProgress(achievement, steps);
            }

            if (_waiting.Remove(id))
            {
                Unlock(achievement);
            }
        }

        _waiting.Clear();
        _waitingSteps.Clear();
    }

    private void Unknown(AchievementDefinition achievement, string id) =>
        Say(LogSeverity.Warning, $"Achievements.{achievement.Name} is {id} on Google Play Games, which project {_settings.ProjectId} has no achievement of in Play Console");

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }
}

/// <summary>Google Play Games as the service that keeps the game's achievements, on Android.</summary>
internal sealed class GooglePlayGamesAchievementService(GooglePlayGames games) : IAchievementService
{
    /// <inheritdoc/>
    public string Name => "Google Play Games";

    /// <inheritdoc/>
    public bool RunsHere => games.RunsHere;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => games.IsUnlocked(achievement);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement) => games.Unlock(achievement);

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps) => games.SetProgress(achievement, steps);
}

/// <summary>Google Play Games as the service that keeps the game's leaderboards, on Android, with a leaderboard screen of its own.</summary>
internal sealed class GooglePlayGamesLeaderboardService(GooglePlayGames games) : ILeaderboardService
{
    /// <inheritdoc/>
    public string Name => "Google Play Games";

    /// <inheritdoc/>
    public bool RunsHere => games.RunsHere;

    /// <inheritdoc/>
    public bool CanShow => games.RunsHere;

    /// <inheritdoc/>
    public void Submit(LeaderboardDefinition board, long score) => games.Submit(board, score);

    /// <inheritdoc/>
    public Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping) =>
        games.Load(board, scope, count, span, stopping);

    /// <inheritdoc/>
    public void Show(LeaderboardDefinition? board, LeaderboardSpan span) => _ = games.Show(board, span);
}
