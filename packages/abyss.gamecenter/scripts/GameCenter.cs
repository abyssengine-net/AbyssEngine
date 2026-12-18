using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GameCenter;

/// <summary>What the package asks of GameKit: the package's Swift on an iPhone or an iPad (<c>GameCenterKit</c>), a stand-in in its tests.</summary>
internal interface IGameCenter
{
    /// <summary>
    /// Sets GameKit's sign-in handler, which signs the player in, showing GameKit's sign-in over the game where it
    /// needs them, and tells <paramref name="center"/> each time it has or hasn't.
    /// </summary>
    void Authenticate(GameCenter center);

    /// <summary>Every achievement App Store Connect has for the game, with how far the player is in each.</summary>
    Task<List<GameCenterProgress>> Achievements();

    /// <summary>Reports how far the player is in each of <paramref name="reports"/>, which Game Center keeps where it is further than its own.</summary>
    Task Report(List<GameCenterProgress> reports);
}

/// <summary>How far the player is in an achievement, as Game Center keeps it and the package's Swift answers.</summary>
/// <param name="Id">Its achievement ID in App Store Connect.</param>
/// <param name="Percent">How far, a whole percent: 100 completes it.</param>
internal sealed record GameCenterProgress(string Id, int Percent);

/// <summary>
/// Game Center as it keeps the game's achievements: each by its achievement ID in App Store Connect, its ID
/// unless Project Settings > Game Center gives it another, on an iPhone or an iPad, once GameKit has signed
/// the player in and loaded theirs.
/// </summary>
/// <remarks>
/// <para>
/// GameKit signs the player in as the game starts, and again each time the game comes back to the front,
/// telling the package each time. Until it has, and has loaded how far the player is in each achievement,
/// what the game unlocks and counts waits, and is sent then. Another player signed in has theirs loaded.
/// </para>
/// <para>
/// Game Center keeps a whole percent of each achievement, not steps: <see cref="SetProgress"/> reports the
/// steps counted as a percent of the achievement's Steps, rounded down, so only its last step completes it.
/// What Game Center didn't keep, as the device was offline, is sent again as GameKit signs the player in
/// again. An ID App Store Connect doesn't have is said once in the log.
/// </para>
/// </remarks>
internal sealed class GameCenter
{
    private const string Source = "game center";

    private readonly IGameCenter _center;
    private readonly GameCenterSettings _settings;
    private readonly AchievementsSettings _achievements;

    // Every achievement App Store Connect has for the game, by ID, with the percent Game Center keeps of it.
    private readonly Dictionary<string, int> _known = new(StringComparer.Ordinal);

    // What the game reported that Game Center doesn't keep yet: before the load, in flight, or not kept.
    private readonly Dictionary<string, int> _waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    // The player signed in, by GameKit's ID for them in this game, and the one whose achievements are loaded.
    private string? _player;
    private string? _loadedFor;
    private bool _loading;

    /// <param name="center">GameKit.</param>
    /// <param name="settings">Project Settings > Game Center.</param>
    /// <param name="achievements">Project Settings > Achievements.</param>
    /// <param name="runsHere">Whether the game runs on iOS, where Game Center does.</param>
    internal GameCenter(IGameCenter center, GameCenterSettings settings, AchievementsSettings achievements, bool runsHere)
    {
        _center = center;
        _settings = settings;
        _achievements = achievements;
        RunsHere = runsHere;
    }

    /// <summary>Whether the game runs where Game Center does: on iOS.</summary>
    internal bool RunsHere { get; }

    /// <summary>Whether GameKit has signed the player in and loaded how far they are in each achievement.</summary>
    internal bool Loaded { get; private set; }

    /// <summary>Has GameKit sign the player in: as the game starts, once.</summary>
    internal void Start()
    {
        if (RunsHere)
        {
            _center.Authenticate(this);
        }
    }

    /// <summary>
    /// What GameKit's sign-in handler said, as the game starts and each time it comes back to the front: a player
    /// signed in, whose achievements are loaded where they aren't, and what Game Center doesn't keep yet sent;
    /// or none, and why where GameKit says.
    /// </summary>
    /// <param name="player">GameKit's ID for the player signed in, in this game; null where none is.</param>
    /// <param name="failure">GameKit's words for why none is; null where it gave none.</param>
    internal Task Authenticated(string? player, string? failure)
    {
        _player = player;
        if (player is null)
        {
            const string Waits = "the player isn't signed in to Game Center, so the game's achievements wait until they are";
            Say(LogSeverity.Info, failure is null ? Waits : $"{Waits}: {failure}");
            return Task.CompletedTask;
        }

        if (Loaded && _loadedFor != player)
        {
            // Another player, as the game was behind: what the game does waits for their achievements.
            Loaded = false;
            _known.Clear();
        }

        return Load();
    }

    /// <summary>Whether the player has <paramref name="achievement"/>, as Game Center has it or the game completed it.</summary>
    internal bool IsUnlocked(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        return RunsHere && id.Length > 0 && PercentOf(id) >= 100;
    }

    /// <summary>Completes <paramref name="achievement"/>, reported as 100 percent; one completed before the player's achievements are loaded waits for them.</summary>
    internal void Unlock(AchievementDefinition achievement) => Send(achievement, 100);

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/>, reported as a whole percent of its Steps,
    /// rounded down. Nothing where Game Center has it as far already; one counted before the player's
    /// achievements are loaded waits for them.
    /// </summary>
    internal void SetProgress(AchievementDefinition achievement, int steps)
    {
        if (achievement.Steps > 0)
        {
            Send(achievement, (int)(Math.Clamp(steps, 0, achievement.Steps) * 100L / achievement.Steps));
        }
    }

    private void Send(AchievementDefinition achievement, int percent)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || percent <= PercentOf(id))
        {
            return;
        }

        if (Loaded && !_known.ContainsKey(id))
        {
            Unknown(achievement, id);
            return;
        }

        _waiting[id] = percent;
        if (Loaded && _player is not null)
        {
            _ = Report([new GameCenterProgress(id, percent)]);
        }
    }

    /// <summary>
    /// Loads how far the player signed in is in each achievement, checks the lists against them, and reports in
    /// one call what Game Center doesn't keep yet. Nothing while it is loading, nor once theirs are loaded with
    /// nothing to report.
    /// </summary>
    private async Task Load()
    {
        if (!RunsHere || _loading || _player is not { } player || (Loaded && _waiting.Count == 0))
        {
            return;
        }

        _loading = true;
        List<GameCenterProgress> loaded;
        try
        {
            loaded = await _center.Achievements();
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not load the player's achievements, so they wait until the game comes back to the front: {failed.Message}");
            return;
        }
        finally
        {
            _loading = false;
        }

        if (_player != player)
        {
            // Another player signed in as these loaded, or none is: theirs, where one is.
            await Load();
            return;
        }

        _known.Clear();
        foreach (GameCenterProgress progress in loaded)
        {
            _known[progress.Id] = progress.Percent;
        }

        if (_loadedFor != player)
        {
            Log.Write(LogSeverity.Info, Source, $"Game Center has the game's {loaded.Count} achievements, and how far the player is in each");
        }

        _loadedFor = player;
        Loaded = true;

        List<GameCenterProgress> reports = [];
        foreach (AchievementDefinition achievement in _achievements.Achievements)
        {
            string id = _settings.IdOf(achievement);
            if (id.Length == 0)
            {
                continue;
            }

            if (!_known.TryGetValue(id, out int kept))
            {
                Unknown(achievement, id);
                _waiting.Remove(id);
            }
            else if (_waiting.TryGetValue(id, out int percent))
            {
                if (percent > kept)
                {
                    reports.Add(new GameCenterProgress(id, percent));
                }
                else
                {
                    _waiting.Remove(id);
                }
            }
        }

        await Report(reports);
    }

    /// <summary>Reports <paramref name="reports"/>, which wait no longer once Game Center keeps them; what it doesn't is sent again as GameKit signs the player in again.</summary>
    private async Task Report(List<GameCenterProgress> reports)
    {
        if (reports.Count == 0)
        {
            return;
        }

        try
        {
            await _center.Report(reports);
        }
        catch (SwiftException failed)
        {
            Say(LogSeverity.Warning, $"Game Center could not keep how far the player is in the game's achievements, so it is sent again as the game comes back to the front: {failed.Message}");
            return;
        }

        foreach (GameCenterProgress report in reports)
        {
            _known[report.Id] = Math.Max(report.Percent, _known.GetValueOrDefault(report.Id));

            // A further percent reported while this one was sent still waits for its own.
            if (_waiting.TryGetValue(report.Id, out int percent) && percent <= report.Percent)
            {
                _waiting.Remove(report.Id);
            }
        }
    }

    /// <summary>How far the player is in the achievement <paramref name="id"/>: as Game Center keeps it, or as the game reported since.</summary>
    private int PercentOf(string id) => Math.Max(_known.GetValueOrDefault(id), _waiting.GetValueOrDefault(id));

    private void Unknown(AchievementDefinition achievement, string id) =>
        Say(LogSeverity.Warning, $"Achievements.{achievement.Name} is {id} on Game Center, which App Store Connect has no achievement of for the game");

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }
}

/// <summary>Game Center as the service that keeps the game's achievements, on iOS.</summary>
internal sealed class GameCenterAchievementService(GameCenter center) : IAchievementService
{
    /// <inheritdoc/>
    public string Name => "Game Center";

    /// <inheritdoc/>
    public bool RunsHere => center.RunsHere;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => center.IsUnlocked(achievement);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement) => center.Unlock(achievement);

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps) => center.SetProgress(achievement, steps);
}
