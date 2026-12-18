using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GooglePlayGames;

/// <summary>What the package asks of Play Games Services: the package's Java on a phone (<c>PlayGamesServices</c>), a stand-in in its tests.</summary>
internal interface IPlayGames
{
    /// <summary>Whether the player is signed in to Play Games, answered once a sign-in under way as the game starts has ended.</summary>
    Task<bool> SignedIn();

    /// <summary>The player's achievements of the game, as Play Games has them.</summary>
    Task<List<PlayAchievement>> Achievements();

    /// <summary>Unlocks a standard achievement by its ID, sent as Play Games syncs.</summary>
    void Unlock(string id);

    /// <summary>Sets an incremental achievement's steps by its ID, where fewer were set; its last step unlocks it.</summary>
    void SetSteps(string id, int steps);
}

/// <summary>An achievement of the game as Play Games has it for the player, as the package's Java answers.</summary>
/// <param name="Id">Its ID in Play Console.</param>
/// <param name="Unlocked">Whether the player has it.</param>
/// <param name="Incremental">Whether Play Games counts its steps: incremental, not standard, in Play Console.</param>
/// <param name="TotalSteps">How many steps it takes, where it is incremental.</param>
/// <param name="CurrentSteps">How many of them the player has taken, where it is incremental.</param>
internal sealed record PlayAchievement(string Id, bool Unlocked, bool Incremental, int TotalSteps, int CurrentSteps);

/// <summary>
/// Google Play Games as it keeps the game's achievements: each by its ID in Play Console, its ID unless Project
/// Settings > Google Play Games gives it another, on Android, once Play Games has signed the player in and
/// loaded theirs.
/// </summary>
/// <remarks>
/// <para>
/// Play Games signs the player in as the game starts. Until it has, and has loaded the player's achievements,
/// what the game unlocks and counts waits, and is sent then; where the player isn't signed in, it is asked
/// again as the game comes back to the front, as the player may have signed in meanwhile.
/// </para>
/// <para>
/// Play Console says whether an achievement is incremental, counting its steps, or standard. An incremental
/// one is unlocked by setting its last step, and an achievement standard there keeps no count. An ID Play
/// Games doesn't have, and steps not as many as Play Console's, are said once in the log.
/// </para>
/// </remarks>
internal sealed class GooglePlayGames
{
    private const string Source = "google play games";

    private readonly IPlayGames _games;
    private readonly GooglePlayGamesSettings _settings;
    private readonly AchievementsSettings _achievements;
    private readonly Dictionary<string, PlayAchievement> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _waitingSteps = new(StringComparer.Ordinal);
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private bool _asking;
    private bool _behind;

    /// <param name="games">Play Games Services.</param>
    /// <param name="settings">Project Settings > Google Play Games.</param>
    /// <param name="achievements">Project Settings > Achievements.</param>
    /// <param name="runsHere">Whether the game runs on Android, where Play Games does.</param>
    internal GooglePlayGames(IPlayGames games, GooglePlayGamesSettings settings, AchievementsSettings achievements, bool runsHere)
    {
        _games = games;
        _settings = settings;
        _achievements = achievements;
        RunsHere = runsHere;
    }

    /// <summary>Whether the game runs where Play Games does: on Android.</summary>
    internal bool RunsHere { get; }

    /// <summary>Whether Play Games has signed the player in and loaded their achievements.</summary>
    internal bool Loaded { get; private set; }

    /// <summary>
    /// Asks Play Games whether the player is signed in and, once they are, for their achievements, then sends what
    /// waited for them: as the game starts, and as it comes back to the front before they are loaded. Nothing
    /// while it is asked already.
    /// </summary>
    internal async Task Connect()
    {
        if (!RunsHere || Loaded || _asking)
        {
            return;
        }

        _asking = true;
        try
        {
            if (!await _games.SignedIn())
            {
                Say(LogSeverity.Info, "the player isn't signed in to Google Play Games, so the game's achievements wait until they are");
                return;
            }

            Load(await _games.Achievements());
        }
        catch (JavaException failed)
        {
            Say(LogSeverity.Warning, $"Google Play Games could not load the player's achievements, so they wait until the game comes back to the front: {failed.Message}");
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>
    /// Follows the game to the background and back, a frame at a time: coming back to the front before the
    /// player's achievements are loaded, it <see cref="Connect"/>s again, as the player may have signed in
    /// to Play Games meanwhile.
    /// </summary>
    /// <param name="inBackground">Whether the game is in the background this frame.</param>
    internal Task Follow(bool inBackground)
    {
        bool back = _behind && !inBackground;
        _behind = inBackground;
        return back ? Connect() : Task.CompletedTask;
    }

    /// <summary>Whether the player has <paramref name="achievement"/>, as Play Games has loaded it or the game unlocked it.</summary>
    internal bool IsUnlocked(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        return RunsHere && id.Length > 0 && (_waiting.Contains(id) || (_known.TryGetValue(id, out PlayAchievement? known) && known.Unlocked));
    }

    /// <summary>Unlocks <paramref name="achievement"/> by its ID in Play Console; one asked for before the player's achievements are loaded waits for them.</summary>
    internal void Unlock(AchievementDefinition achievement)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || IsUnlocked(achievement))
        {
            return;
        }

        if (!Loaded)
        {
            _waiting.Add(id);
            return;
        }

        if (!_known.TryGetValue(id, out PlayAchievement? known))
        {
            Unknown(achievement, id);
            return;
        }

        if (known.Incremental)
        {
            _games.SetSteps(id, known.TotalSteps);
        }
        else
        {
            _games.Unlock(id);
        }

        _known[id] = known with { Unlocked = true, CurrentSteps = known.TotalSteps };
    }

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/>, where Play Console has it incremental: up
    /// to its steps there. Nothing for one standard there, which keeps no count; one counted before the player's
    /// achievements are loaded waits for them.
    /// </summary>
    internal void SetProgress(AchievementDefinition achievement, int steps)
    {
        string id = _settings.IdOf(achievement);
        if (!RunsHere || id.Length == 0 || IsUnlocked(achievement))
        {
            return;
        }

        if (!Loaded)
        {
            _waitingSteps[id] = steps;
            return;
        }

        if (!_known.TryGetValue(id, out PlayAchievement? known))
        {
            Unknown(achievement, id);
            return;
        }

        int counted = Math.Min(steps, known.TotalSteps);
        if (known.Incremental && counted > known.CurrentSteps)
        {
            _games.SetSteps(id, counted);
            _known[id] = known with { CurrentSteps = counted, Unlocked = counted == known.TotalSteps };
        }
    }

    /// <summary>The player's achievements, as Play Games loaded them: checked against the lists, and what waited for them sent.</summary>
    private void Load(List<PlayAchievement> loaded)
    {
        _known.Clear();
        foreach (PlayAchievement achievement in loaded)
        {
            _known[achievement.Id] = achievement;
        }

        Loaded = true;
        Log.Write(LogSeverity.Info, Source, $"Google Play Games has the player's {loaded.Count} achievements of the game");
        foreach (AchievementDefinition achievement in _achievements.Achievements)
        {
            string id = _settings.IdOf(achievement);
            if (id.Length == 0)
            {
                continue;
            }

            if (!_known.TryGetValue(id, out PlayAchievement? known))
            {
                Unknown(achievement, id);
                continue;
            }

            if (known.Incremental && achievement.Steps > 0 && achievement.Steps != known.TotalSteps)
            {
                Say(LogSeverity.Warning, $"Achievements.{achievement.Name} takes {achievement.Steps} steps, and {id} {known.TotalSteps} in Play Console, which counts the steps SetProgress gives as its own: give both the same");
            }

            // What the game counted and unlocked as it waited, in the order it would have been sent.
            if (_waitingSteps.Remove(id, out int steps))
            {
                SetProgress(achievement, steps);
            }

            if (_waiting.Remove(id))
            {
                Unlock(achievement);
            }
        }

        _waiting.Clear();
        _waitingSteps.Clear();
    }

    private void Unknown(AchievementDefinition achievement, string id) =>
        Say(LogSeverity.Warning, $"Achievements.{achievement.Name} is {id} on Google Play Games, which project {_settings.ProjectId} has no achievement of in Play Console");

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }
}

/// <summary>Google Play Games as the service that keeps the game's achievements, on Android.</summary>
internal sealed class GooglePlayGamesAchievementService(GooglePlayGames games) : IAchievementService
{
    /// <inheritdoc/>
    public string Name => "Google Play Games";

    /// <inheritdoc/>
    public bool RunsHere => games.RunsHere;

    /// <inheritdoc/>
    public bool IsUnlocked(AchievementDefinition achievement) => games.IsUnlocked(achievement);

    /// <inheritdoc/>
    public void Unlock(AchievementDefinition achievement) => games.Unlock(achievement);

    /// <inheritdoc/>
    public void SetProgress(AchievementDefinition achievement, int steps) => games.SetProgress(achievement, steps);
}
