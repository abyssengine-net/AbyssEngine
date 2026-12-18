using Abyss.Core;

namespace Abyss.Achievements.Tests;

/// <summary>
/// The editor's Test Achievements: what it keeps outliving it in the project's cache, an achievement locked
/// again and all of them forgotten, a file it can't read, and its window showing each achievement and how far
/// it is, and locking it again.
/// </summary>
[Collection(AchievementsLog.Name)]
public sealed class TestAchievementsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-test-achievements-{Guid.NewGuid():N}");
    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "ACH_WIN_ONE_GAME" };
    private readonly AchievementDefinition _collector = new() { Name = "Collector", Id = "ACH_COLLECTOR", Steps = 100 };
    private readonly AchievementsSettings _settings = new();

    public TestAchievementsTests() =>
        _settings.Achievements = [_firstWin, _collector, new() { Name = "Unnamed", Id = string.Empty }];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string File => Path.Combine(_folder, "cache", TestAchievements.FileName);

    /// <summary>
    /// An unlock, said in the log, and a count of steps are kept in the project's cache, so the next Play
    /// finds them as a real service's are found.
    /// </summary>
    [Fact]
    public void WhatItKeepsOutlivesIt()
    {
        TestAchievements test = Made();
        LogReader log = LogReader.FromNow();
        Assert.False(test.Keeps);
        test.Unlock(_firstWin);
        test.SetProgress(_collector, 30);
        Assert.Equal(["Achievements.FirstWin unlocked"], AchievementsLog.Said(log, LogSeverity.Info));
        Assert.True(System.IO.File.Exists(File));

        TestAchievements next = Made();
        Assert.True(next.Keeps);
        Assert.True(next.IsUnlocked(_firstWin));
        Assert.False(next.IsUnlocked(_collector));
        Assert.Equal(30, next.StepsOf(_collector));
    }

    /// <summary>An achievement locked again is as if the player never had it, its steps forgotten; Reset All forgets them all, in the file too.</summary>
    [Fact]
    public void LockAndResetAllForget()
    {
        TestAchievements test = Made();
        test.Unlock(_firstWin);
        test.SetProgress(_collector, 30);
        test.Unlock(_collector);

        test.Lock(_collector);
        Assert.False(test.IsUnlocked(_collector));
        Assert.Equal(0, test.StepsOf(_collector));
        Assert.True(test.IsUnlocked(_firstWin));

        test.Forget();
        Assert.False(test.Keeps);
        Assert.False(Made().Keeps);
    }

    /// <summary>A file it can't read is said, and it starts with nothing kept, writing a good file at the next change.</summary>
    [Fact]
    public void AFileItCantReadStartsItWithNone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "{ not json");
        LogReader log = LogReader.FromNow();

        TestAchievements test = Made();
        Assert.False(test.IsUnlocked(_firstWin));
        Assert.Single(AchievementsLog.Said(log, LogSeverity.Warning), said => said.StartsWith($"Test Achievements could not be read from {File}, so it starts with none: ", StringComparison.Ordinal));

        test.Unlock(_firstWin);
        Assert.True(Made().IsUnlocked(_firstWin));
    }

    /// <summary>With no project open it keeps what it is told while it lives, and writes nothing.</summary>
    [Fact]
    public void WithNoProjectItKeepsWhatItIsToldWhileItLives()
    {
        var test = new TestAchievements(() => null, () => _settings);
        test.Unlock(_firstWin);
        Assert.True(test.IsUnlocked(_firstWin));
        Assert.False(Directory.Exists(_folder));
    }

    /// <summary>
    /// The window shows each achievement that has an ID, how many of its steps are counted, and a check where it
    /// is unlocked; Lock locks one again, and Reset All, there once anything is kept, forgets them all.
    /// </summary>
    [Fact]
    public void TheWindowShowsEachAndLocksIt()
    {
        TestAchievements test = Made();
        Assert.Equal(["row FirstWin##ACH_WIN_ONE_GAME None", "row Collector 0/100##ACH_COLLECTOR None"], Drawn(test));

        test.Unlock(_firstWin);
        test.SetProgress(_collector, 30);
        Assert.Equal(
            [
                "row FirstWin##ACH_WIN_ONE_GAME Check", "button Lock##ACH_WIN_ONE_GAME",
                "row Collector 30/100##ACH_COLLECTOR None", "button Lock##ACH_COLLECTOR",
                "separator", "button Reset All",
            ],
            Drawn(test));

        test.Unlock(_collector);
        Assert.Contains("row Collector 100/100##ACH_COLLECTOR Check", Drawn(test));

        Drawn(test, "Lock##ACH_WIN_ONE_GAME");
        Assert.False(test.IsUnlocked(_firstWin));
        Assert.True(test.IsUnlocked(_collector));

        Drawn(test, "Reset All");
        Assert.False(test.Keeps);
        Assert.Equal(["row FirstWin##ACH_WIN_ONE_GAME None", "row Collector 0/100##ACH_COLLECTOR None"], Drawn(test));
    }

    private TestAchievements Made() => new(() => File, () => _settings);

    private static List<string> Drawn(TestAchievements test, string? pressed = null)
    {
        var ui = new Pressing(pressed);
        TestAchievementsWindow.Draw(ui, test);
        return ui.Said;
    }
}
