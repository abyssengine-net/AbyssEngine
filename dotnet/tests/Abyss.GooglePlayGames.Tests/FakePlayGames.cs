using Abyss.Core;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// Play Games Services as a test stands in for it: the player signed in or not, their achievements as Play
/// Console has them, and each call written down, as <c>unlock CgkI</c> or <c>steps CgkI 30</c>.
/// </summary>
internal sealed class FakePlayGames : IPlayGames
{
    /// <summary>What was asked and sent, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The game's achievements as Play Console has them, with the player's.</summary>
    public List<PlayAchievement> Known { get; } = [];

    /// <summary>What asking whether the player is signed in answers: signed in, at once, unless a test holds it.</summary>
    public Func<Task<bool>> SignedInAnswer { get; set; } = () => Task.FromResult(true);

    /// <summary>What loading the player's achievements answers: <see cref="Known"/>, at once, unless a test holds it or fails it.</summary>
    public Func<Task<List<PlayAchievement>>>? AchievementsAnswer { get; set; }

    public Task<bool> SignedIn()
    {
        Calls.Add("signed in?");
        return SignedInAnswer();
    }

    public Task<List<PlayAchievement>> Achievements()
    {
        Calls.Add("achievements");
        return AchievementsAnswer?.Invoke() ?? Task.FromResult<List<PlayAchievement>>([.. Known]);
    }

    public void Unlock(string id) => Calls.Add($"unlock {id}");

    public void SetSteps(string id, int steps) => Calls.Add($"steps {id} {steps}");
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
