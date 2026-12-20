using Abyss.Core;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// Play Games Services as a test stands in for it: the player signed in or not, their achievements as Play
/// Console has them, a leaderboard's scores, and each call written down, as <c>sign in</c>, <c>unlock CgkI</c>,
/// <c>steps CgkI 30</c>, <c>score CgkI 500</c>, <c>scores CgkI span friends around count</c> or <c>show CgkI span</c>.
/// </summary>
internal sealed class FakePlayGames : IPlayGames
{
    /// <summary>What was asked and sent, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The game's achievements as Play Console has them, with the player's.</summary>
    public List<PlayAchievement> Known { get; } = [];

    /// <summary>What asking whether the player is signed in answers: signed in, at once, unless a test holds it.</summary>
    public Func<Task<bool>> SignedInAnswer { get; set; } = () => Task.FromResult(true);

    /// <summary>What Play Games' sign-in answers as it closes: signed in, at once, unless a test has the player decline or fails it.</summary>
    public Func<Task<bool>> SignInAnswer { get; set; } = () => Task.FromResult(true);

    /// <summary>What loading the player's achievements answers: <see cref="Known"/>, at once, unless a test holds it or fails it.</summary>
    public Func<Task<List<PlayAchievement>>>? AchievementsAnswer { get; set; }

    /// <summary>What loading scores answers: none, at once, unless a test gives some.</summary>
    public Func<Task<PlayScores>> ScoresAnswer { get; set; } = () => Task.FromResult(new PlayScores([], null, 0, LargerIsBetter: true, string.Empty, string.Empty));

    /// <summary>What opening the leaderboard screen answers: opened, at once, unless a test fails it.</summary>
    public Func<Task> ShowAnswer { get; set; } = () => Task.CompletedTask;

    public Task<bool> SignedIn()
    {
        Calls.Add("signed in?");
        return SignedInAnswer();
    }

    public Task<bool> SignIn()
    {
        Calls.Add("sign in");
        return SignInAnswer();
    }

    public Task<List<PlayAchievement>> Achievements()
    {
        Calls.Add("achievements");
        return AchievementsAnswer?.Invoke() ?? Task.FromResult<List<PlayAchievement>>([.. Known]);
    }

    public void Unlock(string id) => Calls.Add($"unlock {id}");

    public void SetSteps(string id, int steps) => Calls.Add($"steps {id} {steps}");

    public void SubmitScore(string id, long score) => Calls.Add($"score {id} {score}");

    public Task<PlayScores> Scores(string id, int span, bool friends, bool around, int count)
    {
        Calls.Add($"scores {id} {span} {(friends ? "friends" : "public")} {(around ? "around" : "top")} {count}");
        return ScoresAnswer();
    }

    public Task Show(string id, int span)
    {
        Calls.Add($"show {id} {span}");
        return ShowAnswer();
    }
}

/// <summary>The tests that read the package's log, one at a time, as it is the process's.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PlayGamesLog
{
    public const string Name = "Google Play Games' log";

    /// <summary>The package's lines of <paramref name="severity"/> since <paramref name="log"/> began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "google play games" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
