using Abyss.Core;

namespace Abyss.Achievements;

/// <summary>
/// The player's achievements, Project Settings > Achievements by their keys, kept by the service that runs
/// where the game does: Test Achievements in the editor, and in a build the first a package added that runs
/// there, such as Steam. The world's service: <c>world.Services.Get&lt;PlayerAchievements&gt;()</c>.
/// </summary>
/// <remarks>
/// <para>
/// The same calls go to every service, so the game's code is the same on each, with no <c>#if</c>. Where no
/// service runs - a web build, a build for a store with none - <see cref="Service"/> is null, and the calls
/// change nothing kept.
/// </para>
/// <para>
/// A call that changes nothing sends nothing: an achievement unlocked once, or a count of steps the same as
/// the last, so one made every frame costs nothing. What the game does before the service is picked, as
/// its plugins build, is sent as soon as it is. Engine thread.
/// </para>
/// </remarks>
public sealed class PlayerAchievements
{
    private const string Source = "achievements";

    private readonly AchievementsSettings _settings;
    private readonly List<IAchievementService> _services = [];
    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _progress = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private IAchievementService? _service;
    private bool _started;

    /// <summary>The player's achievements of <paramref name="settings"/>, kept by no service until one is picked.</summary>
    internal PlayerAchievements(AchievementsSettings settings) => _settings = settings;

    /// <summary>The name of the service that keeps the achievements, <c>Steam</c>; null before the game starts, or where none runs.</summary>
    public string? Service => _service?.Name;

    /// <summary>
    /// Gives a service to keep achievements where it <see cref="IAchievementService.RunsHere"/>: what a service's
    /// package does as its plugin builds. A built game uses the first given that runs where it does.
    /// </summary>
    /// <param name="service">The service.</param>
    public void AddService(IAchievementService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (_started)
        {
            Say(LogSeverity.Warning, $"{service.Name} was given after the game started, when the service was picked already");
            return;
        }

        _services.Add(service);
    }

    /// <summary>Unlocks <paramref name="achievement"/> for the player; nothing where it is unlocked already.</summary>
    /// <param name="achievement">The achievement: <c>Achievements.FirstWin</c>.</param>
    public void Unlock(AchievementKey achievement)
    {
        if (DefinitionOf(achievement) is not { } defined || !_unlocked.Add(defined.Id))
        {
            return;
        }

        if (_service is { } service && !service.IsUnlocked(defined))
        {
            service.Unlock(defined);
        }
    }

    /// <summary>Whether the player has <paramref name="achievement"/>: unlocked in this game, or kept as theirs by the service.</summary>
    /// <param name="achievement">The achievement: <c>Achievements.FirstWin</c>.</param>
    public bool IsUnlocked(AchievementKey achievement) =>
        DefinitionOf(achievement) is { } defined && (_unlocked.Contains(defined.Id) || (_service?.IsUnlocked(defined) ?? false));

    /// <summary>
    /// Counts <paramref name="steps"/> of an achievement that has <see cref="AchievementDefinition.Steps"/>, such as
    /// 30 of 100 coins found, where the service shows the player how far they are; the last of its steps unlocks it.
    /// Nothing where it is the count given last, or the achievement is unlocked.
    /// </summary>
    /// <remarks>
    /// The game keeps its own count, as it does its other saves, and gives it here as it changes: a count is never
    /// added to, so one sent twice is counted once.
    /// </remarks>
    /// <param name="achievement">The achievement: <c>Achievements.Collector</c>.</param>
    /// <param name="steps">How many of its steps the player has taken; more than it has counts as all of them.</param>
    public void SetProgress(AchievementKey achievement, int steps)
    {
        if (DefinitionOf(achievement) is not { } defined)
        {
            return;
        }

        if (defined.Steps <= 0)
        {
            Say(LogSeverity.Error, $"Achievements.{achievement} has no Steps in Project Settings > Achievements, so Unlock unlocks it, not SetProgress");
            return;
        }

        if (steps < 0)
        {
            Say(LogSeverity.Error, $"progress of Achievements.{achievement} is counted from 0, not {steps}");
            return;
        }

        int counted = Math.Min(steps, defined.Steps);
        if ((_progress.TryGetValue(defined.Id, out int last) && last == counted) || _unlocked.Contains(defined.Id))
        {
            return;
        }

        _progress[defined.Id] = counted;
        if (_service is { } service && !service.IsUnlocked(defined))
        {
            service.SetProgress(defined, counted);
        }

        if (counted == defined.Steps)
        {
            Unlock(achievement);
        }
    }

    /// <summary>
    /// Picks the service, once every plugin has built and given the services it has, and sends it what the game
    /// did meanwhile: in the editor <paramref name="editorService"/>, else the first given that runs here.
    /// </summary>
    /// <param name="inEditor">Whether the game plays in the editor.</param>
    /// <param name="editorService">The editor's Test Achievements; null where the game plays elsewhere.</param>
    internal void Start(bool inEditor, IAchievementService? editorService)
    {
        _started = true;
        _service = inEditor ? editorService : _services.FirstOrDefault(service => service.RunsHere);
        if (_service is not { } service)
        {
            Log.Write(LogSeverity.Info, Source, "no achievement service runs where the game does, so its achievements are kept nowhere");
            return;
        }

        Log.Write(LogSeverity.Info, Source, $"achievements are kept by {service.Name}");
        foreach (AchievementDefinition defined in _settings.Achievements)
        {
            if (service.IsUnlocked(defined))
            {
                continue;
            }

            if (_progress.TryGetValue(defined.Id, out int steps))
            {
                service.SetProgress(defined, steps);
            }

            if (_unlocked.Contains(defined.Id))
            {
                service.Unlock(defined);
            }
        }
    }

    private AchievementDefinition? DefinitionOf(AchievementKey achievement)
    {
        if (_settings.Of(achievement) is { Id.Length: > 0 } defined)
        {
            return defined;
        }

        Say(LogSeverity.Error, $"Achievements.{achievement} is not in Project Settings > Achievements, or has no ID");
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
