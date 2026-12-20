using System.Globalization;
using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam;

/// <summary>
/// Steam as the game plays: the player, the language they play it in, Steam's overlay, what the friends list
/// shows them doing, and the game's stats and DLC of Project Settings > Steam by their keys; and Steam's floating
/// keyboard, which comes up by itself for a text field the player types into on a Steam Deck. The world's service:
/// <c>world.Services.Get&lt;Steam&gt;()</c>. The game's achievements are <see cref="PlayerAchievements"/>', and
/// its leaderboards <c>PlayerLeaderboards</c>', which Steam keeps in a build.
/// </summary>
/// <remarks>
/// <para>
/// Where the game plays without Steam - Project Settings has no App ID, Steam isn't running, the game is a
/// dedicated server - <see cref="Connected"/> is false and every call does nothing, answering false or zero,
/// so the same code runs with Steam and without it.
/// </para>
/// <para>
/// The package sends what changes to Steam itself: an unlocked achievement at the end of its frame, as
/// Steam shows its popup only once it has it; stats at most once a minute, as Steam asks of a game
/// (<c>ISteamUserStats::StoreStats</c>), or at once with <see cref="Store"/>; and all of it as the game
/// stops. A call that changes nothing sends nothing, so one made every frame costs nothing.
/// </para>
/// <para>
/// A key Project Settings no longer lists, or an API name Steam doesn't know, is said once in the log,
/// and the call does nothing.
/// </para>
/// </remarks>
public sealed class Steam
{
    /// <summary>The least time between two sends of stats: Steam's "on the order of minutes".</summary>
    internal static readonly TimeSpan StoreEvery = TimeSpan.FromMinutes(1);

    /// <summary>How long Steam has after the game connects to load the player's achievements before an unlock waiting for them is said to fail.</summary>
    internal static readonly TimeSpan LoadWait = TimeSpan.FromSeconds(10);

    private const string Source = "steam";

    private readonly ISteamClient _client;
    private readonly SteamSettings _settings;
    private readonly AchievementsSettings _achievements;
    private readonly Func<TimeSpan> _clock;
    private readonly List<SteamEvent> _events = [];
    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _locked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Current, int Max)> _progress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _stats = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, bool> _dlc = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly List<SteamPresenceValue> _presence = [];

    private bool _open;
    private bool _loaded;
    private bool _changed;
    private bool _unlocking;
    private TimeSpan _connectedAt;
    private TimeSpan? _storedAt;
    private string? _presenceToken;
    private int? _asked;
    private ulong _keyboardFor;

    /// <summary>
    /// Steam for a game of <paramref name="settings"/> and <paramref name="achievements"/>, through <paramref name="client"/>,
    /// its time read from <paramref name="clock"/>.
    /// </summary>
    internal Steam(ISteamClient client, SteamSettings settings, AchievementsSettings achievements, Func<TimeSpan> clock)
    {
        _client = client;
        _settings = settings;
        _achievements = achievements;
        _clock = clock;
        Leaderboards = new SteamLeaderboards(client, settings, clock, () => Connected, () => Player, Say);
    }

    /// <summary>Raised on the engine thread as Steam's overlay is shown, with true, and hidden, with false: where a game pauses.</summary>
    public event Action<bool>? OverlayChanged;

    /// <summary>Raised on the engine thread as the player gets a DLC of Project Settings > Steam while the game plays.</summary>
    public event Action<SteamDlcKey>? DlcInstalled;

    /// <summary>Whether the game is connected to Steam, which all else here needs.</summary>
    public bool Connected { get; private set; }

    /// <summary>The player on Steam; an ID of zero and no name where the game isn't connected.</summary>
    public SteamPlayer Player { get; private set; } = new(0, string.Empty);

    /// <summary>
    /// The language the player plays the game in on Steam, as BCP 47 writes it: <c>en</c>, <c>zh-Hans</c>,
    /// <c>pt-BR</c>. A built game starts in it where the player hasn't chosen one in the game. Null where
    /// the game isn't connected.
    /// </summary>
    public string? Language { get; private set; }

    /// <summary>Whether Steam's overlay is over the game: <see cref="OverlayChanged"/> as a value. Steam draws it only over a game it started.</summary>
    public bool OverlayShown { get; private set; }

    /// <summary>The game's leaderboards on Steam, which keep them in a build.</summary>
    internal SteamLeaderboards Leaderboards { get; }

    /// <summary>Project Settings > Steam, as the game plays.</summary>
    internal SteamSettings Settings => _settings;

    /// <summary>Whether Steam has the player's achievements and stats, asked of it where it hasn't said.</summary>
    internal bool StatsLoaded
    {
        get
        {
            if (Connected && !_loaded)
            {
                Probe();
            }

            return _loaded;
        }
    }

    /// <summary>
    /// Shows the player Steam's popup of their progress toward <paramref name="achievement"/>:
    /// <paramref name="current"/> of <paramref name="max"/>. It neither unlocks it nor keeps the progress,
    /// which <see cref="PlayerAchievements.SetProgress"/> does; nothing where that progress was shown last, or it is unlocked.
    /// </summary>
    /// <param name="achievement">The achievement: <c>Achievements.Collector</c>.</param>
    /// <param name="current">How far the player is: 30 of 100 coins.</param>
    /// <param name="max">How far it goes, more than <paramref name="current"/>.</param>
    public void ShowProgress(AchievementKey achievement, int current, int max)
    {
        if (!Connected || ApiNameOf(achievement) is not { } name)
        {
            return;
        }

        if (current < 0 || max <= current)
        {
            Say(LogSeverity.Error, $"progress of Achievements.{achievement} is shown as a number from 0 up to less than its most, not {current} of {max}");
            return;
        }

        if (_progress.TryGetValue(name, out (int Current, int Max) shown) && shown == (current, max))
        {
            return;
        }

        if (_unlocked.Contains(name) || Unlocked(name))
        {
            return;
        }

        _progress[name] = (current, max);
        if (!_client.ShowProgress(name, (uint)current, (uint)max) && _loaded)
        {
            Unknown(achievement, name);
        }
    }

    /// <summary>The value of <paramref name="stat"/>, a whole number for an Int stat; zero where the game isn't connected.</summary>
    /// <param name="stat">The stat: <c>SteamStats.Kills</c>.</param>
    public double Stat(SteamStatKey stat) =>
        Connected && _settings.Of(stat) is { } defined && Defined(stat, defined) is { } name ? Read(stat, defined, name) ?? 0 : 0;

    /// <summary>
    /// Sets <paramref name="stat"/> to <paramref name="value"/>, sent to Steam with the next send: a whole number
    /// for an Int stat. An Average Rate stat changes by <see cref="AddToRate"/> alone.
    /// </summary>
    /// <param name="stat">The stat: <c>SteamStats.Kills</c>.</param>
    /// <param name="value">Its value.</param>
    public void SetStat(SteamStatKey stat, double value)
    {
        if (!Connected || _settings.Of(stat) is not { } defined || Defined(stat, defined) is not { } name)
        {
            return;
        }

        switch (defined.Kind)
        {
            case SteamStatKind.AverageRate:
                Say(LogSeverity.Error, $"SteamStats.{stat} is an Average Rate, which AddToRate changes");
                return;

            case SteamStatKind.Int when value != Math.Floor(value) || value < int.MinValue || value > int.MaxValue:
                Say(LogSeverity.Error, $"SteamStats.{stat} is an Int, which can't be {value.ToString(CultureInfo.InvariantCulture)}");
                return;

            case SteamStatKind.Float when !double.IsFinite(value) || Math.Abs(value) > float.MaxValue:
                Say(LogSeverity.Error, $"SteamStats.{stat} is a Float, which can't be {value.ToString(CultureInfo.InvariantCulture)}");
                return;
        }

        double kept = defined.Kind == SteamStatKind.Int ? value : (float)value;
        if (Read(stat, defined, name) is not { } now || now == kept)
        {
            return;
        }

        bool set = defined.Kind == SteamStatKind.Int ? _client.SetIntStat(name, (int)kept) : _client.SetFloatStat(name, (float)kept);
        if (set)
        {
            _stats[name] = kept;
            _changed = true;
        }
        else
        {
            Say(LogSeverity.Error, $"Steam did not set {name} (SteamStats.{stat}) to {value.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>Adds <paramref name="amount"/> to <paramref name="stat"/>: a kill, a game won. Nothing for zero.</summary>
    /// <param name="stat">The stat: <c>SteamStats.Kills</c>.</param>
    /// <param name="amount">What to add, below zero to take away: a whole number for an Int stat.</param>
    public void AddToStat(SteamStatKey stat, double amount)
    {
        if (amount != 0 && Connected)
        {
            SetStat(stat, Stat(stat) + amount);
        }
    }

    /// <summary>
    /// Adds to an Average Rate stat, which Steam averages over the time the player plays: <paramref name="count"/>
    /// over <paramref name="over"/>, such as the meters run since the last time it was added to.
    /// </summary>
    /// <param name="stat">The stat: <c>SteamStats.AverageSpeed</c>.</param>
    /// <param name="count">What was counted, zero or more.</param>
    /// <param name="over">The time it was counted over, more than zero.</param>
    public void AddToRate(SteamStatKey stat, double count, TimeSpan over)
    {
        if (!Connected || _settings.Of(stat) is not { } defined || Defined(stat, defined) is not { } name)
        {
            return;
        }

        if (defined.Kind != SteamStatKind.AverageRate)
        {
            Say(LogSeverity.Error, $"SteamStats.{stat} is no Average Rate, so SetStat and AddToStat change it");
            return;
        }

        if (!(count >= 0) || count > float.MaxValue || over <= TimeSpan.Zero)
        {
            Say(LogSeverity.Error, $"SteamStats.{stat} is added to with a count of zero or more over a time longer than zero");
            return;
        }

        if (_client.AddToRate(name, (float)count, over.TotalSeconds))
        {
            // Steam averages it itself, so what it is now is Steam's to say.
            _stats.Remove(name);
            _changed = true;
        }
        else if (_loaded)
        {
            Say(LogSeverity.Error, $"Steam has no Average Rate stat {name} in app {_settings.AppId}, which SteamStats.{stat} names");
        }
    }

    /// <summary>Whether the player owns <paramref name="dlc"/> and has it installed; false where the game isn't connected.</summary>
    /// <param name="dlc">The DLC: <c>SteamDlc.Soundtrack</c>.</param>
    public bool Has(SteamDlcKey dlc)
    {
        if (!Connected)
        {
            return false;
        }

        if (_settings.Of(dlc) is not { AppId: > 0 } defined)
        {
            Say(LogSeverity.Error, $"SteamDlc.{dlc} is not in Project Settings > Steam, or has no App ID");
            return false;
        }

        if (!_dlc.TryGetValue(defined.AppId, out bool has))
        {
            has = _client.HasDlc(defined.AppId);
            _dlc[defined.AppId] = has;
        }

        return has;
    }

    /// <summary>
    /// Shows the player's friends what they are doing, under their name in the friends list: <paramref name="presence"/>'s
    /// token in the game's rich presence localization in Steamworks, in each friend's language, with
    /// <paramref name="values"/> where its text names them, <c>%level%</c>. A value the last call gave and this one
    /// doesn't is taken away; nothing where all is as the last call left it, so one made every frame costs nothing.
    /// </summary>
    /// <param name="presence">What the player is doing: <c>SteamPresence.AtLevel</c>.</param>
    /// <param name="values">What its text shows: <c>("level", 3)</c>.</param>
    public void ShowPresence(SteamPresenceKey presence, params ReadOnlySpan<SteamPresenceValue> values)
    {
        if (!Connected)
        {
            return;
        }

        if (_settings.TokenOf(presence) is not { } token)
        {
            Say(LogSeverity.Error, $"SteamPresence.{presence} is not in Project Settings > Steam");
            return;
        }

        if (string.Equals(token, _presenceToken, StringComparison.Ordinal) && Shown(values))
        {
            return;
        }

        if (Refused(values) is { } why)
        {
            Say(LogSeverity.Error, $"SteamPresence.{presence} was not shown: {why}");
            return;
        }

        // The values first, so a friend is never shown the new text with the last one's values.
        foreach (SteamPresenceValue kept in _presence)
        {
            if (!Names(values, kept.Name))
            {
                Present(kept.Name, string.Empty);
            }
        }

        foreach (SteamPresenceValue value in values)
        {
            if (!_presence.Contains(value))
            {
                Present(value.Name, value.Text);
            }
        }

        if (!string.Equals(token, _presenceToken, StringComparison.Ordinal))
        {
            Present(SteamPresenceLimits.Display, token);
        }

        _presenceToken = token;
        _presence.Clear();
        _presence.AddRange(values);
    }

    /// <summary>Shows the player's friends nothing of what they are doing, only the game's name: in its menus. Nothing where nothing is shown.</summary>
    public void ClearPresence()
    {
        if (Connected && (_presenceToken is not null || _presence.Count > 0))
        {
            _client.ClearPresence();
        }

        _presenceToken = null;
        _presence.Clear();
    }

    /// <summary>
    /// Sends what changed to Steam now, where anything did: at the end of a round or a level, where the game
    /// wants a stat's achievement to show at once. The package sends on its own too, so this is never needed.
    /// </summary>
    public void Store()
    {
        if (Connected && (_changed || _unlocking))
        {
            Send(_clock());
        }
    }

    /// <summary>Whether the player has <paramref name="achievement"/>, as Steam has loaded it; false where the game isn't connected.</summary>
    internal bool IsUnlocked(AchievementDefinition achievement)
    {
        if (!Connected)
        {
            return false;
        }

        string name = _settings.ApiNameOf(achievement);
        return _unlocked.Contains(name) || _waiting.Contains(name) || Unlocked(name);
    }

    /// <summary>
    /// Unlocks <paramref name="achievement"/> by its API Name in Steamworks, sent at the end of the frame;
    /// one asked for before Steam has loaded the player's achievements waits for them.
    /// </summary>
    internal void Unlock(AchievementDefinition achievement)
    {
        string name = _settings.ApiNameOf(achievement);
        if (!Connected || name.Length == 0 || _unlocked.Contains(name) || _waiting.Contains(name) || Unlocked(name))
        {
            return;
        }

        if (_client.Unlock(name))
        {
            Found();
            Unlocks(name);
        }
        else if (_loaded)
        {
            Unknown(new AchievementKey(achievement.Name), name);
        }
        else
        {
            // Steam loads the player's achievements as the game connects; until then it unlocks none.
            _waiting.Add(name);
        }
    }

    /// <summary>
    /// Counts <paramref name="steps"/> of <paramref name="achievement"/> in the stat Project Settings > Steam counts
    /// it in, sent with the stats; nothing for one counted in none, which Steam keeps no count of.
    /// </summary>
    internal void SetProgress(AchievementDefinition achievement, int steps)
    {
        if (Connected && _settings.ProgressOf(new AchievementKey(achievement.Name)) is { } stat)
        {
            SetStat(stat, steps);
        }
    }

    /// <summary>
    /// Connects to Steam as the game of Project Settings > Steam, said in the log where it doesn't. True where a
    /// built game was opened outside Steam, and Steam opens it again: the game quits.
    /// </summary>
    /// <param name="inEditor">Whether the game plays in the editor, where it is never started again.</param>
    /// <param name="headless">Whether it is a dedicated server, which plays without Steam.</param>
    /// <param name="launched">Whether Steam or the editor started it, saying the App ID in <c>SteamAppId</c>.</param>
    internal bool Start(bool inEditor, bool headless, bool launched)
    {
        uint appId = _settings.AppId;
        if (appId == 0)
        {
            Log.Write(LogSeverity.Warning, Source, "Project Settings > Steam has no App ID, so the game plays without Steam");
            return false;
        }

        if (headless)
        {
            Log.Write(LogSeverity.Info, Source, "a dedicated server plays without Steam");
            return false;
        }

        if (!inEditor && _settings.StartThroughSteam && !launched && _client.RestartThroughSteam(appId))
        {
            Log.Write(LogSeverity.Info, Source, $"the game was opened outside Steam, so Steam opens it again as app {appId}");
            return true;
        }

        if (_client.Connect(appId) is { } why)
        {
            Log.Write(LogSeverity.Warning, Source, $"{why}, so the game plays without Steam");
            return false;
        }

        _open = true;
        Connected = true;
        _connectedAt = _clock();
        Player = new SteamPlayer(_client.PlayerId(), _client.PlayerName());
        Language = SteamLanguages.Bcp47(_client.GameLanguage());
        Log.Write(LogSeverity.Info, Source, $"connected to Steam as app {appId}");
        return false;
    }

    /// <summary>What a frame does: takes what Steam posted, and sends what changed where it is time to.</summary>
    internal void Step()
    {
        if (!Connected)
        {
            return;
        }

        _events.Clear();
        _client.Pump(_events);
        foreach (SteamEvent posted in _events)
        {
            Take(posted);
        }

        if (!Connected)
        {
            return;
        }

        Leaderboards.Step();
        TimeSpan now = _clock();
        if (!_loaded)
        {
            Probe();
        }

        if (_waiting.Count > 0)
        {
            UnlockWaiting(now);
        }

        if (_unlocking || (_changed && (_storedAt is not { } stored || now - stored >= StoreEvery)))
        {
            Send(now);
        }
    }

    /// <summary>
    /// What a frame does for Steam's floating keyboard, after <see cref="Step"/>: shows it for the field being typed into,
    /// read from <paramref name="typing"/>, each time a keyboard is asked for while Steam runs in Big Picture - on a Steam
    /// Deck in its Gaming Mode, or a television - and takes it away as focus leaves the field. A press on the field it is
    /// shown for, which places the caret, leaves it as it is. Nothing where Project Settings > Steam has Show Keyboard off.
    /// </summary>
    /// <param name="typing">The field being typed into, read only where the keyboard may be shown.</param>
    internal void Type(Func<SteamTyping?> typing)
    {
        if (!Connected || !_settings.ShowKeyboard)
        {
            return;
        }

        if (typing() is not { } field)
        {
            _asked = null;
            DismissKeyboard();
            return;
        }

        if (field.Asked == _asked)
        {
            return;
        }

        _asked = field.Asked;
        if (field.Field == _keyboardFor || !_client.BigPicture())
        {
            return;
        }

        if (_client.ShowKeyboard(field.Mode, field.X, field.Y, field.Width, field.Height))
        {
            _keyboardFor = field.Field;
        }
        else
        {
            Say(LogSeverity.Warning, "Steam did not show its keyboard for the text field typed into");
        }
    }

    /// <summary>
    /// The app's achievements as Steam has them, in Steamworks' order: each one's API name, its name in the game's
    /// language, and whether the player has it. None until Steam has loaded them.
    /// </summary>
    internal List<(string ApiName, string Name, bool Unlocked)> AchievementsOnSteam()
    {
        var listed = new List<(string ApiName, string Name, bool Unlocked)>();
        if (!Connected)
        {
            return listed;
        }

        int count = _client.AchievementCount();
        for (int index = 0; index < count; index++)
        {
            string name = _client.AchievementName(index);
            if (name.Length > 0)
            {
                listed.Add((name, _client.AchievementText(name, "name"), _client.Achievement(name, out bool unlocked) && unlocked));
            }
        }

        return listed;
    }

    /// <summary>The value of <paramref name="stat"/> as Steam has it now; null where Steam has no such stat.</summary>
    internal double? StatOnSteam(SteamStatDefinition stat)
    {
        if (!Connected || stat.ApiName.Length == 0)
        {
            return null;
        }

        return stat.Kind == SteamStatKind.Int
            ? _client.IntStat(stat.ApiName, out int whole) ? whole : null
            : _client.FloatStat(stat.ApiName, out float part) ? part : null;
    }

    /// <summary>The player's rich presence as Steam has it, each key and its value.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> PresenceOnSteam() => Connected ? _client.PresenceOf(Player.Id) : [];

    /// <summary>Locks the achievement of <paramref name="apiName"/> again on Steam, sent at the end of the frame: the editor's, to try it once more.</summary>
    internal void Lock(string apiName)
    {
        if (!Connected || !_client.Lock(apiName))
        {
            return;
        }

        _unlocked.Remove(apiName);
        _locked.Add(apiName);
        _progress.Remove(apiName);
        _unlocking = true;
        Log.Write(LogSeverity.Info, Source, $"achievement {apiName} locked again");
    }

    /// <summary>Sets each of the player's stats back to its default and locks every achievement on Steam: the editor's, to play as if for the first time.</summary>
    internal void ResetAll()
    {
        if (!Connected)
        {
            return;
        }

        if (!_client.ResetAll())
        {
            Log.Write(LogSeverity.Warning, Source, "Steam did not reset the player's stats and achievements");
            return;
        }

        _unlocked.Clear();
        _locked.Clear();
        _stats.Clear();
        _progress.Clear();
        _changed = false;
        Log.Write(LogSeverity.Info, Source, "the player's stats and achievements were reset on Steam");
    }

    /// <summary>Sends what changed, and lets go of Steam: as the game stops.</summary>
    internal void Stop()
    {
        if (Connected && (_changed || _unlocking))
        {
            _client.Store();
        }

        // In the editor the process outlives Play, and Steam would go on showing what it did.
        ClearPresence();
        if (Connected)
        {
            DismissKeyboard();
        }

        _asked = null;
        _keyboardFor = 0;

        Leaderboards.Stop();
        if (_open)
        {
            _client.Disconnect();
        }

        _open = false;
        Connected = false;
        OverlayShown = false;
    }

    private void Take(SteamEvent posted)
    {
        switch (posted)
        {
            case SteamEvent.Overlay(bool shown) when shown != OverlayShown:
                OverlayShown = shown;
                Raise(OverlayChanged, shown, nameof(OverlayChanged));
                break;

            case SteamEvent.StatsReceived(_, int result, ulong player) when player == Player.Id:
                if (result == SteamResult.Ok)
                {
                    Loaded();
                }
                else
                {
                    Say(LogSeverity.Warning, $"Steam could not load the player's stats and achievements (result {result})");
                }

                break;

            case SteamEvent.StatsStored(_, int result) when result != SteamResult.Ok:
                // Steam puts back what it refused, so what is kept here is no longer what it has.
                _stats.Clear();
                if (result == SteamResult.InvalidParam)
                {
                    Log.Write(LogSeverity.Warning, Source, "Steam refused a stat that broke its rules in Steamworks, such as going down where it only goes up, and put it back");
                }
                else
                {
                    Log.Write(LogSeverity.Warning, Source, $"Steam could not store the stats and achievements (result {result}); they are sent again later");
                    _changed = true;
                }

                break;

            case SteamEvent.AchievementStored(_, string name, 0, 0):
                Log.Write(LogSeverity.Info, Source, $"achievement {name} unlocked");
                break;

            case SteamEvent.DlcInstalled(uint appId):
                _dlc[appId] = true;
                foreach (SteamDlcDefinition dlc in _settings.Dlc.Where(dlc => dlc.AppId == appId))
                {
                    Raise(DlcInstalled, new SteamDlcKey(dlc.Name), nameof(DlcInstalled));
                }

                break;

            case SteamEvent.Closing:
                Log.Write(LogSeverity.Warning, Source, "the Steam client is closing, so the game plays on without Steam");
                Connected = false;
                Leaderboards.Lost();
                break;

            case SteamEvent.CallDone or SteamEvent.PersonaChanged:
                Leaderboards.Take(posted);
                break;

            case SteamEvent.KeyboardClosed:
                _keyboardFor = 0;
                break;
        }
    }

    /// <summary>Takes Steam's floating keyboard away, where the package showed it.</summary>
    private void DismissKeyboard()
    {
        if (_keyboardFor == 0)
        {
            return;
        }

        _keyboardFor = 0;
        _client.DismissKeyboard();
    }

    /// <summary>Whether <paramref name="values"/> are those shown last, in whatever order: what was shown holds no name twice.</summary>
    private bool Shown(ReadOnlySpan<SteamPresenceValue> values)
    {
        if (values.Length != _presence.Count)
        {
            return false;
        }

        foreach (SteamPresenceValue value in values)
        {
            if (!_presence.Contains(value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Why Steam would not take <paramref name="values"/> as a rich presence's; null where it would.</summary>
    private static string? Refused(ReadOnlySpan<SteamPresenceValue> values)
    {
        if (values.Length >= SteamPresenceLimits.Keys)
        {
            return $"Steam keeps {SteamPresenceLimits.Keys} values at most, the text's own among them, and it was given {values.Length}";
        }

        for (int at = 0; at < values.Length; at++)
        {
            string name = values[at].Name;
            if (name.Length == 0)
            {
                return "a value has no name";
            }

            if (string.Equals(name, SteamPresenceLimits.Display, StringComparison.OrdinalIgnoreCase))
            {
                return $"{SteamPresenceLimits.Display} is the text's own, which the presence names";
            }

            if (!SteamPresenceLimits.Fits(name, SteamPresenceLimits.KeyMax))
            {
                return $"the name {name} is longer than the {SteamPresenceLimits.KeyMax - 1} bytes Steam takes";
            }

            if (!SteamPresenceLimits.Fits(values[at].Text, SteamPresenceLimits.ValueMax))
            {
                return $"{name} is longer than the {SteamPresenceLimits.ValueMax - 1} bytes Steam takes";
            }

            for (int other = 0; other < at; other++)
            {
                // Steam's keys are its own, whatever their case.
                if (string.Equals(values[other].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{name} is given twice";
                }
            }
        }

        return null;
    }

    private static bool Names(ReadOnlySpan<SteamPresenceValue> values, string name)
    {
        foreach (SteamPresenceValue value in values)
        {
            if (string.Equals(value.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void Present(string key, string value)
    {
        if (!_client.SetPresence(key, value))
        {
            Say(LogSeverity.Warning, $"Steam did not take the rich presence {key}");
        }
    }

    /// <summary>Steam posted that it has the player's achievements and stats: what was kept of them is read again.</summary>
    private void Loaded()
    {
        _unlocked.Clear();
        _locked.Clear();
        _stats.Clear();
        Found();
    }

    /// <summary>
    /// Steam has the player's achievements and stats, as it posted or as a read found: the lists are checked against
    /// them the first time. Steam posts it only for the first connection of a process, so a second Play finds it by reading.
    /// </summary>
    private void Found()
    {
        if (!_loaded)
        {
            _loaded = true;
            Check();
        }
    }

    /// <summary>
    /// Whether Steam has loaded the player's achievements and stats, where Steam says nothing of it: asked of the first
    /// the lists name, or by whether Steam lists any of the app's achievements, which it does once it has them.
    /// </summary>
    private void Probe()
    {
        bool known = _achievements.Achievements.Select(_settings.ApiNameOf).FirstOrDefault(name => name.Length > 0) is { } achievement
            ? _client.Achievement(achievement, out _)
            : _settings.Stats.FirstOrDefault(stat => stat.ApiName.Length > 0) is { } stat
                ? stat.Kind == SteamStatKind.Int ? _client.IntStat(stat.ApiName, out _) : _client.FloatStat(stat.ApiName, out _)
                : _client.AchievementCount() > 0;
        if (known)
        {
            Loaded();
        }
    }

    /// <summary>
    /// Says each achievement of Project Settings > Achievements and each stat of Project Settings > Steam that Steam
    /// doesn't have: one renamed or removed in Steamworks. Each achievement it reads is kept, so Steam is asked of it once.
    /// </summary>
    private void Check()
    {
        foreach (AchievementDefinition achievement in _achievements.Achievements)
        {
            string name = _settings.ApiNameOf(achievement);
            if (name.Length == 0 || _unlocked.Contains(name) || _locked.Contains(name))
            {
                continue;
            }

            if (_client.Achievement(name, out bool unlocked))
            {
                (unlocked ? _unlocked : _locked).Add(name);
            }
            else
            {
                Say(LogSeverity.Warning, $"Achievements.{achievement.Name} is {name} on Steam, which app {_settings.AppId} has no achievement of in Steamworks");
            }
        }

        foreach (SteamStatDefinition stat in _settings.Stats.Where(stat => stat.ApiName.Length > 0))
        {
            bool known = stat.Kind == SteamStatKind.Int ? _client.IntStat(stat.ApiName, out _) : _client.FloatStat(stat.ApiName, out _);
            if (!known)
            {
                Say(LogSeverity.Warning, $"Project Settings > Steam lists the {Named(stat.Kind)} stat {stat.ApiName}, which app {_settings.AppId} has none of in Steamworks, or not of that Type");
            }
        }
    }

    /// <summary>A stat's Type as Project Settings and Steamworks show it.</summary>
    private static string Named(SteamStatKind kind) => kind switch
    {
        SteamStatKind.Float => "Float",
        SteamStatKind.AverageRate => "Average Rate",
        _ => "Int",
    };

    private void UnlockWaiting(TimeSpan now)
    {
        foreach (string name in _waiting.ToArray())
        {
            if (_client.Unlock(name))
            {
                _waiting.Remove(name);
                Found();
                Unlocks(name);
            }
            else if (_loaded || now - _connectedAt >= LoadWait)
            {
                _waiting.Remove(name);
                Say(LogSeverity.Error, _loaded
                    ? $"Steam has no achievement {name} in app {_settings.AppId}, so it was not unlocked"
                    : $"Steam had not loaded the player's achievements {LoadWait.TotalSeconds} seconds after the game connected, so {name} was not unlocked");
            }
        }
    }

    private void Unlocks(string name)
    {
        _unlocked.Add(name);
        _locked.Remove(name);
        _unlocking = true;
    }

    private void Send(TimeSpan now)
    {
        // Tried again no sooner than a minute on, sent or not: Steam has nothing to store until it has
        // loaded the player's stats, and keeps what is set until it does.
        _storedAt = now;
        _unlocking = false;
        if (_client.Store())
        {
            _changed = false;
        }
    }

    /// <summary>Whether Steam says the player has the achievement of <paramref name="name"/>, kept either way once it says.</summary>
    private bool Unlocked(string name)
    {
        if (_locked.Contains(name))
        {
            return false;
        }

        if (!_client.Achievement(name, out bool unlocked))
        {
            return false;
        }

        (unlocked ? _unlocked : _locked).Add(name);
        Found();
        return unlocked;
    }

    /// <summary>The value of a stat as Steam has it, kept once read; null, said, where Steam has no such stat.</summary>
    private double? Read(SteamStatKey stat, SteamStatDefinition defined, string name)
    {
        if (_stats.TryGetValue(name, out double kept))
        {
            return kept;
        }

        double? read = defined.Kind == SteamStatKind.Int
            ? _client.IntStat(name, out int whole) ? whole : null
            : _client.FloatStat(name, out float part) ? part : null;
        if (read is { } value)
        {
            _stats[name] = value;
            Found();
        }
        else if (_loaded)
        {
            Say(LogSeverity.Error, $"Steam has no {defined.Kind} stat {name} in app {_settings.AppId}, which SteamStats.{stat} names");
        }

        return read;
    }

    /// <summary>The API Name of <paramref name="achievement"/> on Steam; null, said, where Project Settings > Achievements has no such achievement, or no ID.</summary>
    private string? ApiNameOf(AchievementKey achievement)
    {
        if (_achievements.Of(achievement) is { } defined && _settings.ApiNameOf(defined) is { Length: > 0 } name)
        {
            return name;
        }

        Say(LogSeverity.Error, $"Achievements.{achievement} is not in Project Settings > Achievements, or has no ID");
        return null;
    }

    private string? Defined(SteamStatKey stat, SteamStatDefinition defined)
    {
        if (defined.ApiName.Length > 0)
        {
            return defined.ApiName;
        }

        Say(LogSeverity.Error, $"SteamStats.{stat} has no API Name in Project Settings > Steam");
        return null;
    }

    private void Unknown(AchievementKey achievement, string name) =>
        Say(LogSeverity.Error, $"Steam has no achievement {name} in app {_settings.AppId}, which Achievements.{achievement} names");

    /// <summary>Writes <paramref name="message"/> to the log the first time it is said: a call made every frame says it once.</summary>
    private void Say(LogSeverity severity, string message)
    {
        if (_said.Add(message))
        {
            Log.Write(severity, Source, message);
        }
    }

    /// <summary>Raises <paramref name="raised"/>, the event <paramref name="name"/>, writing what a handler throws to the log, so Steam's events go on reaching the game.</summary>
    private static void Raise<T>(Action<T>? raised, T value, string name)
    {
        if (raised is null)
        {
            return;
        }

        foreach (Action<T> handler in raised.GetInvocationList().Cast<Action<T>>())
        {
            try
            {
                handler(value);
            }
            catch (Exception thrown)
            {
                Log.Write(LogSeverity.Error, Source, $"a handler of Steam.{name} threw: {thrown}");
            }
        }
    }
}

/// <summary>The player on Steam.</summary>
/// <param name="Id">Their Steam ID, the same in every game.</param>
/// <param name="Name">Their name on Steam, which they can change.</param>
public readonly record struct SteamPlayer(ulong Id, string Name);
