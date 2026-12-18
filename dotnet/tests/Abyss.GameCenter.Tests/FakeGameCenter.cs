using Abyss.Core;

namespace Abyss.GameCenter.Tests;

/// <summary>
/// GameKit as a test stands in for it: the game's achievements as App Store Connect has them, with how far
/// the player is in each, and each call written down, as <c>authenticate</c> or <c>report first_win 100</c>.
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
