using Abyss.Core;

namespace Abyss.Achievements.Tests;

/// <summary>A service a test scripts: whether it runs, what the player has there, and what it was told.</summary>
internal sealed class FakeService(string name = "Fake") : IAchievementService
{
    public string Name => name;

    public bool RunsHere { get; set; } = true;

    /// <summary>The achievements the player has there, by ID.</summary>
    public HashSet<string> Unlocked { get; } = new(StringComparer.Ordinal);

    /// <summary>What it was told, in order: <c>unlock ID</c>, <c>progress ID steps</c>.</summary>
    public List<string> Calls { get; } = [];

    public bool IsUnlocked(AchievementDefinition achievement) => Unlocked.Contains(achievement.Id);

    public void Unlock(AchievementDefinition achievement)
    {
        Calls.Add($"unlock {achievement.Id}");
        Unlocked.Add(achievement.Id);
    }

    public void SetProgress(AchievementDefinition achievement, int steps) => Calls.Add($"progress {achievement.Id} {steps}");
}

/// <summary>A window's draw, as a list of what it was asked for, pressing the one button named.</summary>
internal sealed class Pressing(string? pressed = null) : EditorUi
{
    public List<string> Said { get; } = [];

    public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

    public override bool Number(string label, ref float value) => Done($"number {label}");

    public override bool Number(string label, ref int value) => Done($"number {label}");

    public override bool Toggle(string label, ref bool value) => Done($"toggle {label} {value}");

    public override bool Text(string label, ref string value) => Done($"text {label}");

    public override bool Button(string label)
    {
        Said.Add($"button {label}");
        return label == pressed;
    }

    public override void Command(string label, Action<World> run) => Done($"command {label}");

    public override void Heading(string text) => Done($"heading {text}");

    public override void Label(string text) => Done($"label {text}");

    public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text} {icon}");

    public override void Separator() => Done("separator");

    private bool Done(string what)
    {
        Said.Add(what);
        return false;
    }
}

/// <summary>
/// The tests that read the package's log, one at a time: the log is the process's, so one test's lines
/// would be read by another running beside it.
/// </summary>
[CollectionDefinition(Name)]
public sealed class AchievementsLog
{
    public const string Name = "Achievements' log";

    /// <summary>The package's lines of <paramref name="severity"/> since <paramref name="log"/> began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "achievements" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
