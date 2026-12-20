using Abyss.Core;

namespace Abyss.GameCenter.Tests;

/// <summary>
/// GameKit as a test stands in for it: the game's achievements as App Store Connect has them, with how far
/// the player is in each, and each call written down, as <c>authenticate</c>, <c>report first_win 100</c>,
/// <c>score high_score 500</c>, <c>scores high_score 2 public 1 10</c> or <c>show high_score 2</c>.
/// </summary>
internal sealed class FakeGameCenter : IGameCenter
{
    /// <summary>What was asked and reported, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Every achievement App Store Connect has for the game, with the player's percent.</summary>
    public List<GameCenterProgress> Known { get; } = [];

    /// <summary>The Game Center GameKit's sign-in handler would tell, once the package has set it.</summary>
    public GameCenter? Center { get; private set; }

    /// <summary>What loading the player's achievements answers: <see cref="Known"/>, at once, unless a test holds it or fails it.</summary>
    public Func<Task<List<GameCenterProgress>>>? AchievementsAnswer { get; set; }

    /// <summary>What a report answers: kept, at once, unless a test fails it.</summary>
    public Func<Task>? ReportAnswer { get; set; }

    /// <summary>What submitting a score answers: kept, at once, unless a test fails it.</summary>
    public Func<Task>? SubmitAnswer { get; set; }

    /// <summary>What loading scores answers, given the rank they start from: none, unless a test gives some.</summary>
    public Func<int, Task<GameCenterScores>>? ScoresAnswer { get; set; }

    /// <summary>What opening Game Center's screen answers: opened, at once, unless a test fails it.</summary>
    public Func<Task>? ShowAnswer { get; set; }

    public void Authenticate(GameCenter center)
    {
        Calls.Add("authenticate");
        Center = center;
    }

    public Task<List<GameCenterProgress>> Achievements()
    {
        Calls.Add("achievements");
        return AchievementsAnswer?.Invoke() ?? Task.FromResult<List<GameCenterProgress>>([.. Known]);
    }

    public Task Report(List<GameCenterProgress> reports)
    {
        Calls.Add("report " + string.Join(", ", reports.Select(report => $"{report.Id} {report.Percent}")));
        return ReportAnswer?.Invoke() ?? Task.CompletedTask;
    }

    public Task SubmitScore(string id, long score)
    {
        Calls.Add($"score {id} {score}");
        return SubmitAnswer?.Invoke() ?? Task.CompletedTask;
    }

    public Task<GameCenterScores> Scores(string id, int span, bool friends, int from, int count)
    {
        Calls.Add($"scores {id} {span} {(friends ? "friends" : "public")} {from} {count}");
        return ScoresAnswer?.Invoke(from) ?? Task.FromResult(new GameCenterScores([], null, 0, string.Empty, string.Empty));
    }

    public Task Show(string id, int span)
    {
        Calls.Add($"show {id} {span}");
        return ShowAnswer?.Invoke() ?? Task.CompletedTask;
    }
}

/// <summary>The tests that read the package's log, one at a time, as it is the process's.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GameCenterLog
{
    public const string Name = "Game Center's log";

    /// <summary>The package's lines of <paramref name="severity"/> since <paramref name="log"/> began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "game center" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
