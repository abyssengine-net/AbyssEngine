using Abyss.Core;

namespace Abyss.Leaderboards;

/// <summary>
/// The game's leaderboards, Project Settings > Leaderboards by their keys, kept by the service that runs where the
/// game does: Test Leaderboards in the editor, and in a build the first a package added that runs there, such as
/// Steam. The world's service: <c>world.Services.Get&lt;PlayerLeaderboards&gt;()</c>.
/// </summary>
/// <remarks>
/// <para>
/// The same calls go to every service, so the game's code is the same on each, with no <c>#if</c>. Where no service
/// runs - a web build, a build for a store with none - <see cref="Service"/> is null, a score submitted is kept
/// nowhere, and <see cref="Load"/> answers <see cref="LeaderboardError.NoService"/>.
/// </para>
/// <para>
/// A score no better than the best the game submitted to its leaderboard as it runs sends nothing, so a call made
/// every frame costs nothing. Of what the game submits before the service is picked, as its plugins build, the
/// best is sent as soon as it is. <see cref="Submit"/> and <see cref="Show()"/> are called on the engine thread; <see cref="Load"/> from any
/// code of the game's, the service asked on the engine thread.
/// </para>
/// </remarks>
public sealed class PlayerLeaderboards
{
    /// <summary>The most scores one <see cref="Load"/> loads.</summary>
    public const int MostEntries = 100;

    private const string Source = "leaderboards";

    private static readonly LeaderboardFailure NoServiceHere =
        new(LeaderboardError.NoService, "No leaderboard service runs where the game does: no service's package in the game is for this platform.");

    private readonly LeaderboardsSettings _settings;
    private readonly List<ILeaderboardService> _services = [];
    private readonly Dictionary<string, long> _best = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ILeaderboardService? _service;
    private SynchronizationContext? _engine;
    private CancellationToken _stopping;

    /// <summary>The leaderboards of <paramref name="settings"/>, kept by no service until one is picked.</summary>
    internal PlayerLeaderboards(LeaderboardsSettings settings) => _settings = settings;

    /// <summary>The name of the service that keeps the leaderboards, <c>Steam</c>; null before the game starts, or where none runs.</summary>
    public string? Service => _service?.Name;

    /// <summary>
    /// Whether the service has a leaderboard screen of its own, which <see cref="Show()"/> opens: Google Play Games
    /// and Game Center do, and Test Leaderboards in the editor; Steam doesn't, so a game there draws the scores
    /// <see cref="Load"/> answers.
    /// </summary>
    public bool CanShow => _service?.CanShow ?? false;

    /// <summary>
    /// Gives a service to keep leaderboards where it <see cref="ILeaderboardService.RunsHere"/>: what a service's
    /// package does as its plugin builds. A built game uses the first given that runs where it does.
    /// </summary>
    /// <param name="service">The service.</param>
    public void AddService(ILeaderboardService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (_engine is not null)
        {
            Say(LogSeverity.Warning, $"{service.Name} was given after the game started, when the service was picked already");
            return;
        }

        _services.Add(service);
    }

    /// <summary>
    /// Submits <paramref name="score"/> as the player's on <paramref name="board"/>; nothing where it is no better
    /// than the best the game submitted there as it runs. The service keeps the player's best of every run.
    /// </summary>
    /// <param name="board">The leaderboard: <c>Leaderboards.BestTime</c>.</param>
    /// <param name="score">The score, counted as the leaderboard's <see cref="LeaderboardDefinition.Format"/> says: points, seconds or milliseconds.</param>
    public void Submit(LeaderboardKey board, long score)
    {
        if (DefinitionOf(board) is not { } defined)
        {
            return;
        }

        if (_best.TryGetValue(defined.Id, out long best) && !defined.IsBetter(score, best))
        {
            return;
        }

        _best[defined.Id] = score;
        _service?.Submit(defined, score);
    }

    /// <summary>
    /// Loads at most <paramref name="count"/> scores of <paramref name="board"/>, best first, with the player's own:
    /// the top ones, the ones around the player's, or the friends'. A failure is answered as the result's
    /// <see cref="LeaderboardResult.Failure"/>, not thrown.
    /// </summary>
    /// <param name="board">The leaderboard: <c>Leaderboards.BestTime</c>.</param>
    /// <param name="scope">Whose scores: the top ones, the ones around the player's, or the friends'.</param>
    /// <param name="count">The most scores to load, from 1 to <see cref="MostEntries"/>.</param>
    /// <param name="span">
    /// Which scores, by when they were made: every one, this week's or today's. A service that keeps no daily or
    /// weekly scores, Steam, answers <see cref="LeaderboardError.Unsupported"/> for those.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is not from 1 to <see cref="MostEntries"/>.</exception>
    public Task<LeaderboardResult> Load(LeaderboardKey board, LeaderboardScope scope, int count, LeaderboardSpan span = LeaderboardSpan.AllTime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MostEntries);
        return OnEngine(() => Loading(board, scope, count, span));
    }

    /// <summary>Opens the service's own screen of every leaderboard over the game, where it <see cref="CanShow"/>; the log says why where it doesn't.</summary>
    public void Show() => Showing(null, LeaderboardSpan.AllTime);

    /// <summary>Opens the service's own screen of <paramref name="board"/> over the game, where it <see cref="CanShow"/>; the log says why where it doesn't.</summary>
    /// <param name="board">The leaderboard: <c>Leaderboards.BestTime</c>.</param>
    /// <param name="span">Which of its scores the screen shows first, by when they were made.</param>
    public void Show(LeaderboardKey board, LeaderboardSpan span = LeaderboardSpan.AllTime)
    {
        if (DefinitionOf(board) is { } defined)
        {
            Showing(defined, span);
        }
    }

    /// <summary>
    /// Picks the service, once every plugin has built and given the services it has, and sends it the best score
    /// of each leaderboard the game submitted to meanwhile: in the editor <paramref name="editorService"/>, else the
    /// first given that runs here. Called from the game's code, on the engine thread, which every
    /// <see cref="Load"/> comes back to until <paramref name="stopping"/>.
    /// </summary>
    /// <param name="inEditor">Whether the game plays in the editor.</param>
    /// <param name="editorService">The editor's Test Leaderboards; null where the game plays elsewhere.</param>
    /// <param name="stopping">Cancelled as the game stops.</param>
    internal void Start(bool inEditor, ILeaderboardService? editorService, CancellationToken stopping)
    {
        _engine = SynchronizationContext.Current
            ?? throw new InvalidOperationException("Leaderboards start from the game's code, on the engine thread.");
        _stopping = stopping;
        _service = inEditor ? editorService : _services.FirstOrDefault(service => service.RunsHere);
        _started.TrySetResult();
        if (_service is not { } service)
        {
            Log.Write(LogSeverity.Info, Source, "no leaderboard service runs where the game does, so its scores are kept nowhere");
            return;
        }

        Log.Write(LogSeverity.Info, Source, $"leaderboards are kept by {service.Name}");
        foreach (LeaderboardDefinition defined in _settings.Leaderboards)
        {
            if (defined.Id.Length > 0 && _best.TryGetValue(defined.Id, out long best))
            {
                service.Submit(defined, best);
            }
        }
    }

    private void Showing(LeaderboardDefinition? board, LeaderboardSpan span)
    {
        if (_service is not { } service)
        {
            Say(LogSeverity.Warning, "no leaderboard service runs where the game does, so there is no leaderboard screen to show");
        }
        else if (!service.CanShow)
        {
            Say(LogSeverity.Warning, $"{service.Name} has no leaderboard screen of its own, so Show opens none: draw the scores Load answers, where CanShow is false");
        }
        else
        {
            service.Show(board, span);
        }
    }

    private async Task<LeaderboardResult> Loading(LeaderboardKey board, LeaderboardScope scope, int count, LeaderboardSpan span)
    {
        if (DefinitionOf(board) is not { } defined)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.UnknownLeaderboard, $"Leaderboards.{board} is not in Project Settings > Leaderboards, or has no ID."));
        }

        if (_service is not { } service)
        {
            return LeaderboardResult.Failed(NoServiceHere);
        }

        try
        {
            return await service.Load(defined, scope, count, span, _stopping)
                ?? LeaderboardResult.Failed(new(LeaderboardError.Other, $"{service.Name} answered nothing."));
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            return LeaderboardResult.Failed(new(LeaderboardError.Other, $"{service.Name} failed: {thrown.Message}"));
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> on the engine thread - at once where this is it, else as the next frame's posted
    /// code - once the game has started and its service was picked.
    /// </summary>
    private async Task<T> OnEngine<T>(Func<Task<T>> work)
    {
        await _started.Task.ConfigureAwait(false);
        SynchronizationContext engine = _engine!;
        if (SynchronizationContext.Current == engine)
        {
            return await work();
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration stopped = _stopping.Register(() => done.TrySetCanceled(_stopping));
        engine.Post(static state => _ = ((Func<Task>)state!)(), (Func<Task>)Run);
        return await done.Task.ConfigureAwait(false);

        async Task Run()
        {
            try
            {
                done.TrySetResult(await work());
            }
            catch (OperationCanceledException)
            {
                done.TrySetCanceled();
            }
            catch (Exception thrown)
            {
                done.TrySetException(thrown);
            }
        }
    }

    private LeaderboardDefinition? DefinitionOf(LeaderboardKey board)
    {
        if (_settings.Of(board) is { Id.Length: > 0 } defined)
        {
            return defined;
        }

        Say(LogSeverity.Error, $"Leaderboards.{board} is not in Project Settings > Leaderboards, or has no ID");
        return null;
    }

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }
}
