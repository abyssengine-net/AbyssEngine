using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.Steam;

/// <summary>
/// Steam as the service that keeps the game's leaderboards: each the leaderboard of its ID in Steamworks, made with its
/// Order and Format where the app has none. It runs where the game connected to Steam.
/// </summary>
/// <remarks>Steam keeps each player's best of every score, with no daily or weekly ones, and has no leaderboard screen of its own.</remarks>
internal sealed class SteamLeaderboardService(Steam steam) : ILeaderboardService
{
    /// <inheritdoc/>
    public string Name => "Steam";

    /// <inheritdoc/>
    public bool RunsHere => steam.Connected;

    /// <inheritdoc/>
    public bool CanShow => false;

    /// <inheritdoc/>
    public void Submit(LeaderboardDefinition board, long score) => steam.Leaderboards.Submit(board, score);

    /// <inheritdoc/>
    public Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping) =>
        span == LeaderboardSpan.AllTime
            ? steam.Leaderboards.Load(board, scope, count, stopping)
            : Task.FromResult(LeaderboardResult.Failed(new(LeaderboardError.Unsupported, $"Steam keeps no daily or weekly scores, so there are none of {span} on leaderboard {board.Id}: load LeaderboardSpan.AllTime.")));

    /// <summary>Nothing: Steam has no leaderboard screen, which PlayerLeaderboards says where the game asks for one.</summary>
    public void Show(LeaderboardDefinition? board, LeaderboardSpan span)
    {
    }
}

/// <summary>
/// The game's leaderboards on Steam: each found by its ID once, made where the app has none; the player's best sent as
/// Steam allows; scores loaded with the names of the players who made them.
/// </summary>
/// <remarks>
/// <para>
/// Steam takes one upload at a time, and ten in ten minutes (<c>ISteamUserStats::UploadLeaderboardScore</c>), so a score
/// waits until it may be sent, only the best waiting of each leaderboard kept. One Steam did not take is sent again a
/// minute on. Steam keeps the player's best itself.
/// </para>
/// <para>
/// Steam knows only some players' names, its friends' among them, until asked (<c>ISteamFriends::RequestUserInformation</c>),
/// so a load asks for the rest and waits for them, <see cref="NameWait"/> at most, before it answers.
/// </para>
/// <para>
/// Engine thread, all of it: a load's and an upload's steps are run as Steam answers, by <see cref="Take"/> inside
/// <see cref="Steam.Step"/>, through <see cref="SteamWait{T}"/>, so each of Steam's calls is made there.
/// </para>
/// </remarks>
internal sealed class SteamLeaderboards
{
    /// <summary>The most uploads Steam takes in <see cref="UploadWindow"/>.</summary>
    internal const int UploadsAllowed = 10;

    /// <summary>The time in which Steam takes <see cref="UploadsAllowed"/> uploads.</summary>
    internal static readonly TimeSpan UploadWindow = TimeSpan.FromMinutes(10);

    /// <summary>How long after Steam did not take a score it is sent again.</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    /// <summary>The longest a load waits for the names of the players it loaded before it answers with what Steam knows.</summary>
    internal static readonly TimeSpan NameWait = TimeSpan.FromSeconds(3);

    private const string Source = "steam";

    private readonly ISteamClient _client;
    private readonly SteamSettings _settings;
    private readonly Func<TimeSpan> _clock;
    private readonly Func<bool> _connected;
    private readonly Func<SteamPlayer> _player;
    private readonly Action<LogSeverity, string> _say;

    // Steam's calls not yet answered, by their handles.
    private readonly Dictionary<ulong, SteamWait<SteamEvent?>> _calls = [];

    // Leaderboards found, by their IDs, and those being looked for.
    private readonly Dictionary<string, ulong> _found = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SteamWait<SteamBoard>> _finding = new(StringComparer.Ordinal);

    // The best score waiting to be sent of each leaderboard, by its ID, the first to wait first.
    private readonly OrderedDictionary<string, (LeaderboardDefinition Board, int Score)> _waiting = new(StringComparer.Ordinal);

    // When each upload of the last UploadWindow was sent, the oldest first.
    private readonly Queue<TimeSpan> _sent = new();

    private readonly List<Naming> _naming = [];
    private bool _uploading;
    private TimeSpan _retryAt;

    // The score being sent while its leaderboard is still being found, before Steam has it.
    private (LeaderboardDefinition Board, int Score)? _looking;

    // Whether the game stopped: what Steam answers after it is let go of, unsaid.
    private bool _stopped;

    /// <param name="client">Steam.</param>
    /// <param name="settings">Project Settings > Steam, for its App ID.</param>
    /// <param name="clock">The time.</param>
    /// <param name="connected">Whether the game is connected to Steam.</param>
    /// <param name="player">The player on Steam.</param>
    /// <param name="say">Writes a message to the log the first time it is said.</param>
    internal SteamLeaderboards(ISteamClient client, SteamSettings settings, Func<TimeSpan> clock, Func<bool> connected, Func<SteamPlayer> player, Action<LogSeverity, string> say)
    {
        _client = client;
        _settings = settings;
        _clock = clock;
        _connected = connected;
        _player = player;
        _say = say;
    }

    /// <summary>
    /// Keeps <paramref name="score"/> to send to <paramref name="board"/>'s leaderboard as soon as Steam allows, where it is better
    /// than the one waiting there; one Steam can't hold, outside 32 bits, is said and not sent.
    /// </summary>
    internal void Submit(LeaderboardDefinition board, long score)
    {
        if (score is < int.MinValue or > int.MaxValue)
        {
            _say(LogSeverity.Error, $"Steam keeps scores from {int.MinValue} to {int.MaxValue}, so Leaderboards.{board.Name}'s {score.ToString(CultureInfo.InvariantCulture)} was not sent");
            return;
        }

        Wait(board, (int)score);
    }

    /// <summary>
    /// Loads at most <paramref name="count"/> scores of <paramref name="board"/>'s leaderboard, with the player's own and the names
    /// of the players who made them; what fails is answered as the result's failure.
    /// </summary>
    internal Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, CancellationToken stopping)
    {
        // The game's code goes on from it between frames, never inside Step, where Steam's answers are being taken.
        var done = new TaskCompletionSource<LeaderboardResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (stopping.CanBeCanceled)
        {
            CancellationTokenRegistration stopped = stopping.Register(() => done.TrySetCanceled(stopping));
            _ = done.Task.ContinueWith(_ => stopped.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        _ = Loading(board, scope, count, done);
        return done.Task;
    }

    /// <summary>What a frame does: forgets uploads older than Steam's window, sends the next score where Steam allows, and ends the waits for names that ran out.</summary>
    internal void Step()
    {
        TimeSpan now = _clock();
        foreach (Naming naming in _naming.Where(naming => now >= naming.Until).ToArray())
        {
            _naming.Remove(naming);
            naming.Named.Complete(true);
        }

        while (_sent.TryPeek(out TimeSpan sent) && now - sent >= UploadWindow)
        {
            _sent.Dequeue();
        }

        if (!_uploading && _waiting.Count > 0 && now >= _retryAt && _sent.Count < UploadsAllowed && _connected())
        {
            (_, (LeaderboardDefinition board, int score)) = _waiting.GetAt(0);
            _waiting.RemoveAt(0);
            _ = Upload(board, score);
        }
    }

    /// <summary>What Steam posted for the leaderboards: a call answered, or a player's name known.</summary>
    internal void Take(SteamEvent posted)
    {
        switch (posted)
        {
            case SteamEvent.CallDone(ulong call, var result) when _calls.Remove(call, out SteamWait<SteamEvent?>? answered):
                answered.Complete(result);
                break;

            case SteamEvent.PersonaChanged(ulong player):
                foreach (Naming naming in _naming.ToArray())
                {
                    if (naming.Players.Remove(player) && naming.Players.Count == 0)
                    {
                        _naming.Remove(naming);
                        naming.Named.Complete(true);
                    }
                }

                break;
        }
    }

    /// <summary>Steam is gone: every call it has not answered, and every wait for names, ends with nothing.</summary>
    internal void Lost()
    {
        SteamWait<SteamEvent?>[] calls = [.. _calls.Values];
        _calls.Clear();
        Naming[] naming = [.. _naming];
        _naming.Clear();
        foreach (SteamWait<SteamEvent?> call in calls)
        {
            call.Complete(null);
        }

        foreach (Naming named in naming)
        {
            named.Named.Complete(true);
        }
    }

    /// <summary>As the game stops: says each score still waiting, which is not sent, and lets go of what Steam has not answered.</summary>
    internal void Stop()
    {
        _stopped = true;
        string why = Held();

        // Where a better score of its leaderboard waits, that one is said instead.
        if (_looking is (LeaderboardDefinition looked, int unsent) && !_waiting.ContainsKey(looked.Id))
        {
            _say(LogSeverity.Warning, $"Leaderboards.{looked.Name}'s best, {unsent}, was not sent before the game stopped, as Steam had not found leaderboard {looked.Id} yet");
        }

        foreach ((LeaderboardDefinition board, int score) in _waiting.Values)
        {
            _say(LogSeverity.Warning, $"Leaderboards.{board.Name}'s best, {score}, was not sent before the game stopped{why}");
        }

        _waiting.Clear();
        Lost();
    }

    /// <summary>Why the scores waiting were not sent yet, as the end of a sentence: nothing where the game stopped before a frame could send them.</summary>
    private string Held()
    {
        TimeSpan now = _clock();
        if (!_connected())
        {
            return ", as the game was no longer connected to Steam";
        }

        if (_sent.Count(sent => now - sent < UploadWindow) >= UploadsAllowed)
        {
            return $", as Steam takes {UploadsAllowed} scores in {UploadWindow.TotalMinutes} minutes";
        }

        if (_uploading)
        {
            return ", as Steam takes one score at a time";
        }

        return now < _retryAt ? ", as Steam did not take the last score sent, and scores wait a minute after that" : "";
    }

    private void Wait(LeaderboardDefinition board, int score)
    {
        if (!_waiting.TryGetValue(board.Id, out (LeaderboardDefinition Board, int Score) waiting) || board.IsBetter(score, waiting.Score))
        {
            _waiting[board.Id] = (board, score);
        }
    }

    /// <summary>Sends <paramref name="score"/> to <paramref name="board"/>'s leaderboard, found first; whether Steam kept it, or a better one of the player's.</summary>
    private async SteamWait<bool> Upload(LeaderboardDefinition board, int score)
    {
        _uploading = true;
        _looking = (board, score);
        try
        {
            SteamBoard found = await Find(board);
            _looking = null;
            if (_stopped)
            {
                return false;
            }

            if (found.Failure is { } failure)
            {
                if (failure.CanRetry)
                {
                    Again(board, score, $"Leaderboards.{board.Name}'s score {score} waits to be sent: {failure.Message}");
                }
                else
                {
                    _say(LogSeverity.Error, $"Leaderboards.{board.Name}'s score {score} was not sent: {failure.Message}");
                }

                return false;
            }

            ulong call = _client.UploadScore(found.Handle, score);
            if (call == 0)
            {
                Again(board, score, $"Steam did not take Leaderboards.{board.Name}'s score {score}, so it is sent again in a minute");
                return false;
            }

            _sent.Enqueue(_clock());
            SteamEvent? answer = await Answer(call);
            if (_stopped)
            {
                return false;
            }

            switch (answer)
            {
                case SteamEvent.ScoreUploaded { Success: true, Changed: true, Rank: int rank }:
                    Log.Write(LogSeverity.Info, Source, $"Leaderboards.{board.Name} has the player's {score} on Steam, ranked {rank}");
                    return true;

                case SteamEvent.ScoreUploaded { Success: true }:
                    return true;

                default:
                    Again(board, score, $"Steam did not keep Leaderboards.{board.Name}'s score {score}, so it is sent again in a minute");
                    return false;
            }
        }
        catch (Exception thrown)
        {
            Log.Write(LogSeverity.Error, Source, $"Leaderboards.{board.Name}'s score {score} was not sent: {thrown}");
            return false;
        }
        finally
        {
            _uploading = false;
            _looking = null;
        }
    }

    /// <summary>Keeps <paramref name="score"/> to send again a minute on, where no better waits, and says why, once.</summary>
    private void Again(LeaderboardDefinition board, int score, string why)
    {
        _say(LogSeverity.Warning, why);
        Wait(board, score);
        _retryAt = _clock() + RetryAfter;
    }

    private async SteamWait<bool> Loading(LeaderboardDefinition board, LeaderboardScope scope, int count, TaskCompletionSource<LeaderboardResult> done)
    {
        try
        {
            done.TrySetResult(await Loaded(board, scope, count));
        }
        catch (Exception thrown)
        {
            done.TrySetException(thrown);
        }

        return true;
    }

    private async SteamWait<LeaderboardResult> Loaded(LeaderboardDefinition board, LeaderboardScope scope, int count)
    {
        if (!_connected())
        {
            return LeaderboardResult.Failed(new(LeaderboardError.NotConnected, "The game is not connected to Steam."));
        }

        SteamBoard found = await Find(board);
        if (found.Failure is { } unfound)
        {
            return LeaderboardResult.Failed(unfound);
        }

        ulong handle = found.Handle;
        ulong me = _player().Id;
        if (scope == LeaderboardScope.Friends)
        {
            SteamScores friends = await Download(board, handle, SteamLeaderboardRequest.Friends, 0, 0);
            if (friends.Failure is { } failed)
            {
                return LeaderboardResult.Failed(failed);
            }

            // Ranked among the friends, as Steam gives each its rank on the whole leaderboard.
            SteamScore[] ranked = [.. friends.Scores.OrderBy(score => score.Rank)];
            SteamScore[] shown = ranked[..Math.Min(count, ranked.Length)];
            await Names(shown, me);
            int place = Array.FindIndex(ranked, score => score.Player == me);
            return new LeaderboardResult(
                [.. shown.Select((score, at) => Entry(score, at + 1, me))],
                place < 0 ? null : Entry(ranked[place], place + 1, me),
                ranked.Length);
        }

        SteamScore? own = null;
        int first = 1;
        if (scope == LeaderboardScope.AroundPlayer)
        {
            // The player's own first, then the scores around it by rank: Steam's own request around the player says
            // nothing of how it ends near the top, or where the player has no score.
            SteamScores mine = await Download(board, handle, SteamLeaderboardRequest.AroundUser, 0, 0);
            if (mine.Failure is { } failed)
            {
                return LeaderboardResult.Failed(failed);
            }

            own = Of(mine.Scores, me);
            if (own is { Rank: int rank })
            {
                first = Math.Clamp(rank - ((count - 1) / 2), 1, Math.Max(1, _client.ScoreCount(handle) - count + 1));
            }
        }

        SteamScores loaded = await Download(board, handle, SteamLeaderboardRequest.Global, first, first + count - 1);
        if (loaded.Failure is { } unloaded)
        {
            return LeaderboardResult.Failed(unloaded);
        }

        own = Of(loaded.Scores, me) ?? own;
        if (own is null && scope == LeaderboardScope.Top)
        {
            SteamScores mine = await Download(board, handle, SteamLeaderboardRequest.AroundUser, 0, 0);
            if (mine.Failure is { } failed)
            {
                return LeaderboardResult.Failed(failed);
            }

            own = Of(mine.Scores, me);
        }

        int total = _client.ScoreCount(handle);
        await Names(loaded.Scores, me);
        return new LeaderboardResult(
            [.. loaded.Scores.Select(score => Entry(score, score.Rank, me))],
            own is { } kept ? Entry(kept, kept.Rank, me) : null,
            total);
    }

    private static SteamScore? Of(IReadOnlyList<SteamScore> scores, ulong player)
    {
        foreach (SteamScore score in scores)
        {
            if (score.Player == player)
            {
                return score;
            }
        }

        return null;
    }

    private LeaderboardEntry Entry(SteamScore score, int rank, ulong me) =>
        new(rank, score.Player == me ? _player().Name : _client.NameOf(score.Player), score.Score, score.Player == me);

    /// <summary>
    /// The leaderboard of <paramref name="board"/>'s ID, found once and kept, made with its Order and Format where the app has
    /// none; one being looked for is waited for.
    /// </summary>
    private SteamWait<SteamBoard> Find(LeaderboardDefinition board)
    {
        if (_found.TryGetValue(board.Id, out ulong handle))
        {
            return SteamWait<SteamBoard>.Done(new SteamBoard(handle, null));
        }

        if (_finding.TryGetValue(board.Id, out SteamWait<SteamBoard>? under))
        {
            return under;
        }

        var finding = new SteamWait<SteamBoard>();
        _finding[board.Id] = finding;
        _ = Finding(board, finding);
        return finding;
    }

    private async SteamWait<bool> Finding(LeaderboardDefinition board, SteamWait<SteamBoard> finding)
    {
        SteamBoard found;
        try
        {
            found = await Found(board);
        }
        catch (Exception thrown)
        {
            found = new SteamBoard(0, new(LeaderboardError.Other, $"Steam failed to find leaderboard {board.Id}: {thrown.Message}"));
        }

        _finding.Remove(board.Id);
        finding.Complete(found);
        return true;
    }

    private async SteamWait<SteamBoard> Found(LeaderboardDefinition board)
    {
        int sort = board.Order == LeaderboardOrder.LowerIsBetter ? SteamLeaderboardSort.Ascending : SteamLeaderboardSort.Descending;
        int display = board.Format switch
        {
            LeaderboardFormat.Seconds => SteamLeaderboardDisplay.Seconds,
            LeaderboardFormat.Milliseconds => SteamLeaderboardDisplay.Milliseconds,
            _ => SteamLeaderboardDisplay.Numeric,
        };
        ulong call = _connected() ? _client.FindLeaderboard(board.Id, sort, display) : 0;
        if (call == 0)
        {
            return _connected()
                ? new SteamBoard(0, new(LeaderboardError.UnknownLeaderboard, $"Steam did not look for a leaderboard named {board.Id}: Steam takes a name of {SteamEvents.NameMax - 1} bytes at most."))
                : new SteamBoard(0, new(LeaderboardError.NotConnected, "The game is not connected to Steam."));
        }

        switch (await Answer(call))
        {
            case SteamEvent.LeaderboardFound { Found: true, Leaderboard: ulong handle }:
                _found[board.Id] = handle;
                int sorted = _client.SortOf(handle);
                if (sorted is SteamLeaderboardSort.Ascending or SteamLeaderboardSort.Descending && sorted != sort)
                {
                    _say(LogSeverity.Warning, $"Leaderboards.{board.Name} is {(board.Order == LeaderboardOrder.LowerIsBetter ? "Lower Is Better" : "Higher Is Better")} in Project Settings > Leaderboards, but Steam ranks the {(sorted == SteamLeaderboardSort.Ascending ? "lowest" : "highest")} score first on leaderboard {board.Id}, by its Sort Method in Steamworks: make the two the same");
                }

                return new SteamBoard(handle, null);

            case SteamEvent.LeaderboardFound:
                return new SteamBoard(0, new(LeaderboardError.UnknownLeaderboard, $"Steam has no leaderboard named {board.Id} in app {_settings.AppId}, and could not make one."));

            default:
                return new SteamBoard(0, new(LeaderboardError.NotConnected, $"Steam could not be reached to find leaderboard {board.Id}."));
        }
    }

    private async SteamWait<SteamScores> Download(LeaderboardDefinition board, ulong handle, int request, int start, int end)
    {
        ulong call = _connected() ? _client.DownloadScores(handle, request, start, end) : 0;
        if (call == 0)
        {
            return new SteamScores([], new(_connected() ? LeaderboardError.Other : LeaderboardError.NotConnected, $"Steam did not load the scores of leaderboard {board.Id}."));
        }

        return await Answer(call) is SteamEvent.ScoresDownloaded downloaded
            ? new SteamScores(downloaded.Scores, null)
            : new SteamScores([], new(LeaderboardError.NotConnected, $"Steam could not be reached to load the scores of leaderboard {board.Id}."));
    }

    /// <summary>Steam's answer to the call of <paramref name="call"/>: null where it failed, or Steam is gone.</summary>
    private SteamWait<SteamEvent?> Answer(ulong call)
    {
        var answered = new SteamWait<SteamEvent?>();
        _calls[call] = answered;
        return answered;
    }

    /// <summary>Asks Steam for the names it doesn't know of the players of <paramref name="scores"/>, and waits for them, <see cref="NameWait"/> at most.</summary>
    private SteamWait<bool> Names(IEnumerable<SteamScore> scores, ulong me)
    {
        var players = new HashSet<ulong>(scores.Select(score => score.Player).Where(player => player != me && _client.RequestName(player)));
        if (players.Count == 0)
        {
            return SteamWait<bool>.Done(true);
        }

        var naming = new Naming(players, new SteamWait<bool>(), _clock() + NameWait);
        _naming.Add(naming);
        return naming.Named;
    }

    /// <summary>A leaderboard found, by its handle, or why it wasn't.</summary>
    private readonly record struct SteamBoard(ulong Handle, LeaderboardFailure? Failure);

    /// <summary>The scores of a download, or why there are none.</summary>
    private readonly record struct SteamScores(IReadOnlyList<SteamScore> Scores, LeaderboardFailure? Failure);

    /// <summary>A load waiting for the names of <paramref name="Players"/>, until <paramref name="Until"/> at the latest.</summary>
    private sealed record Naming(HashSet<ulong> Players, SteamWait<bool> Named, TimeSpan Until);
}

/// <summary>
/// What a leaderboard's work waits for from Steam - a call's answer, a leaderboard found, players' names known - and what a
/// method of that work returns. Unlike a task's, what awaits it is run by <see cref="Complete"/> itself, at once and on its
/// thread, so all of that work runs inside <see cref="Steam.Step"/> on the engine thread, where Steam's calls are made, never
/// on the thread pool. Such a method awaits nothing else.
/// </summary>
/// <typeparam name="T">What it ends with.</typeparam>
[AsyncMethodBuilder(typeof(SteamWaitBuilder<>))]
internal sealed class SteamWait<T> : INotifyCompletion
{
    private List<Action>? _waiting;
    private T _result = default!;
    private ExceptionDispatchInfo? _thrown;

    /// <summary>Whether it has ended.</summary>
    public bool IsCompleted { get; private set; }

    /// <summary>The method that returns it, as its builder keeps it once it first waits.</summary>
    internal IAsyncStateMachine? Machine { get; set; }

    /// <summary>One ended already with <paramref name="result"/>.</summary>
    public static SteamWait<T> Done(T result) => new() { IsCompleted = true, _result = result };

    /// <summary>Itself, so it is awaited.</summary>
    public SteamWait<T> GetAwaiter() => this;

    /// <summary>Runs <paramref name="continuation"/> as it ends: at once where it has.</summary>
    public void OnCompleted(Action continuation)
    {
        if (IsCompleted)
        {
            continuation();
            return;
        }

        (_waiting ??= []).Add(continuation);
    }

    /// <summary>What it ended with; what the method that returns it threw, thrown again.</summary>
    public T GetResult()
    {
        _thrown?.Throw();
        return _result;
    }

    /// <summary>Ends it with <paramref name="result"/>, running what awaits it; nothing where it has ended.</summary>
    public void Complete(T result)
    {
        if (IsCompleted)
        {
            return;
        }

        _result = result;
        End();
    }

    /// <summary>Ends it with what the method that returns it threw; nothing where it has ended.</summary>
    public void Fail(Exception thrown)
    {
        if (IsCompleted)
        {
            return;
        }

        _thrown = ExceptionDispatchInfo.Capture(thrown);
        End();
    }

    private void End()
    {
        IsCompleted = true;
        List<Action>? waiting = _waiting;
        _waiting = null;
        foreach (Action continuation in waiting ?? [])
        {
            continuation();
        }
    }
}

/// <summary>
/// What makes a method returning <see cref="SteamWait{T}"/>: it runs at once, as it is called, and on again as each wait it
/// awaits ends, where that one ends.
/// </summary>
/// <typeparam name="T">What the method ends with.</typeparam>
internal struct SteamWaitBuilder<T>
{
    // Made as the method is called, not as it is first asked for: the method's copy and its caller's share it.
    private SteamWait<T> _wait;

    /// <summary>A builder for one call of the method.</summary>
    public static SteamWaitBuilder<T> Create() => new() { _wait = new SteamWait<T>() };

    /// <summary>What the method returns.</summary>
    public readonly SteamWait<T> Task => _wait;

    /// <summary>Runs the method up to its first wait.</summary>
    public readonly void Start<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine => stateMachine.MoveNext();

    /// <summary>Nothing: the method is kept by <see cref="AwaitOnCompleted"/>.</summary>
    public readonly void SetStateMachine(IAsyncStateMachine stateMachine)
    {
    }

    /// <summary>Ends what the method returns with what it returned.</summary>
    public readonly void SetResult(T result) => _wait.Complete(result);

    /// <summary>Ends what the method returns with what it threw.</summary>
    public readonly void SetException(Exception exception) => _wait.Fail(exception);

    /// <summary>Runs the method on as <paramref name="awaiter"/> ends: the method kept the first time, as it is then.</summary>
    public readonly void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : INotifyCompletion
        where TStateMachine : IAsyncStateMachine
    {
        IAsyncStateMachine machine = _wait.Machine ??= stateMachine;
        awaiter.OnCompleted(machine.MoveNext);
    }

    /// <summary>As <see cref="AwaitOnCompleted"/>.</summary>
    public readonly void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ICriticalNotifyCompletion
        where TStateMachine : IAsyncStateMachine => AwaitOnCompleted(ref awaiter, ref stateMachine);
}
