namespace Abyss.Steam.Tests;

/// <summary>
/// Steam as a test stands in for it: a player, their achievements and stats as Steamworks would have
/// them, what the game set and stored, and what Steam posts, queued by the test for the next frame.
/// </summary>
internal sealed class FakeSteam : ISteamClient
{
    /// <summary>The events Steam posts at the next pump.</summary>
    public Queue<SteamEvent> Posted { get; } = new();

    /// <summary>Achievements Steamworks has, by API name, and whether the player has each.</summary>
    public Dictionary<string, bool> Achievements { get; } = new(StringComparer.Ordinal);

    /// <summary>Int stats Steamworks has, by API name.</summary>
    public Dictionary<string, int> Ints { get; } = new(StringComparer.Ordinal);

    /// <summary>Float and Average Rate stats Steamworks has, by API name.</summary>
    public Dictionary<string, float> Floats { get; } = new(StringComparer.Ordinal);

    /// <summary>The DLC the player has, by App ID.</summary>
    public HashSet<uint> Dlc { get; } = [];

    /// <summary>Whether Steam has loaded the player's achievements and stats; until it has, each is unknown.</summary>
    public bool Loaded { get; set; } = true;

    /// <summary>Why connecting fails; null where it connects.</summary>
    public string? Refusal { get; set; }

    /// <summary>Whether Steam starts the game again where asked.</summary>
    public bool Restarts { get; set; } = true;

    /// <summary>The App ID the game asked Steam to start it again as, if it did.</summary>
    public uint? RestartedAs { get; private set; }

    /// <summary>The App ID the game connected as, if it did.</summary>
    public uint? ConnectedAs { get; private set; }

    /// <summary>Whether the game is connected.</summary>
    public bool Connected { get; private set; }

    /// <summary>How many times it let go of Steam.</summary>
    public int Disconnects { get; private set; }

    /// <summary>How many times the game sent what changed.</summary>
    public int Stores { get; private set; }

    /// <summary>Each call the game made that changes something, in order: <c>unlock ACH_WIN</c>, <c>int NumWins 3</c>, <c>store</c>.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>How many times each achievement's state was asked for, by API name.</summary>
    public Dictionary<string, int> Asked { get; } = new(StringComparer.Ordinal);

    /// <summary>The player's Steam ID.</summary>
    public const ulong Me = 76561197960287930;

    /// <summary>The leaderboards Steamworks has, by name.</summary>
    public Dictionary<string, FakeBoard> Leaderboards { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether finding a leaderboard the app has none of makes it.</summary>
    public bool MakesLeaderboards { get; set; } = true;

    /// <summary>The player's friends, by Steam ID.</summary>
    public HashSet<ulong> Friends { get; } = [];

    /// <summary>The names Steam knows, by Steam ID.</summary>
    public Dictionary<ulong, string> Names { get; } = [];

    /// <summary>The names Steam knows only once asked, by Steam ID: each known, and said, at the pump after it is asked for, while <see cref="NamesArrive"/>.</summary>
    public Dictionary<ulong, string> NamesOnRequest { get; } = [];

    /// <summary>Whether a name asked for arrives.</summary>
    public bool NamesArrive { get; set; } = true;

    /// <summary>Whether Steam answers its calls, at the next pump; while false, the answers wait.</summary>
    public bool Answering { get; set; } = true;

    /// <summary>Whether Steam's calls fail, answered with nothing.</summary>
    public bool CallsFail { get; set; }

    /// <summary>Whether Steam takes the calls asked of it, giving each a handle; while false, each is refused with zero.</summary>
    public bool TakesCalls { get; set; } = true;

    /// <summary>Whether an upload Steam answers is said to have failed.</summary>
    public bool UploadsFail { get; set; }

    /// <summary>What the player reads of each achievement, its name in the game's language, by API name.</summary>
    public Dictionary<string, string> AchievementNames { get; } = new(StringComparer.Ordinal);

    /// <summary>The player's rich presence as Steam has it, each key and its value, in the order each was first set.</summary>
    public List<KeyValuePair<string, string>> Presence { get; } = [];

    /// <summary>Whether Steam takes the rich presence set.</summary>
    public bool TakesPresence { get; set; } = true;

    /// <summary>Whether Steam resets the player's stats and achievements where asked.</summary>
    public bool Resets { get; set; } = true;

    /// <summary>Whether Steam runs in Big Picture, as on a Steam Deck in its Gaming Mode.</summary>
    public bool InBigPicture { get; set; } = true;

    /// <summary>Whether Steam shows its floating keyboard where asked.</summary>
    public bool ShowsKeyboard { get; set; } = true;

    /// <summary>How many times the game asked whether Steam runs in Big Picture.</summary>
    public int BigPictureAsked { get; private set; }

    private readonly List<SteamEvent> _answers = [];
    private readonly List<ulong> _requested = [];
    private ulong _nextCall = 1000;

    public string? Missing => null;

    public bool RestartThroughSteam(uint appId)
    {
        if (Restarts)
        {
            RestartedAs = appId;
        }

        return Restarts;
    }

    public string? Connect(uint appId)
    {
        if (Refusal is not null)
        {
            return Refusal;
        }

        ConnectedAs = appId;
        Connected = true;
        return null;
    }

    public void Disconnect()
    {
        Connected = false;
        Disconnects++;
    }

    public void Pump(List<SteamEvent> into)
    {
        while (Posted.TryDequeue(out SteamEvent? posted))
        {
            into.Add(posted);
        }

        if (NamesArrive)
        {
            foreach (ulong player in _requested)
            {
                Names[player] = NamesOnRequest[player];
                NamesOnRequest.Remove(player);
                into.Add(new SteamEvent.PersonaChanged(player));
            }

            _requested.Clear();
        }

        if (Answering)
        {
            into.AddRange(_answers);
            _answers.Clear();
        }
    }

    public ulong PlayerId() => Me;

    public string PlayerName() => "Gabe";

    public string GameLanguage() => "brazilian";

    public bool Achievement(string apiName, out bool unlocked)
    {
        Asked[apiName] = Asked.GetValueOrDefault(apiName) + 1;
        unlocked = false;
        return Loaded && Achievements.TryGetValue(apiName, out unlocked);
    }

    public bool Unlock(string apiName)
    {
        if (!Loaded || !Achievements.ContainsKey(apiName))
        {
            return false;
        }

        Achievements[apiName] = true;
        Calls.Add($"unlock {apiName}");
        return true;
    }

    public bool ShowProgress(string apiName, uint current, uint max)
    {
        if (!Loaded || !Achievements.ContainsKey(apiName))
        {
            return false;
        }

        Calls.Add($"progress {apiName} {current}/{max}");
        return true;
    }

    public bool IntStat(string apiName, out int value)
    {
        value = 0;
        return Loaded && Ints.TryGetValue(apiName, out value);
    }

    public bool FloatStat(string apiName, out float value)
    {
        value = 0;
        return Loaded && Floats.TryGetValue(apiName, out value);
    }

    public bool SetIntStat(string apiName, int value)
    {
        if (!Loaded || !Ints.ContainsKey(apiName))
        {
            return false;
        }

        Ints[apiName] = value;
        Calls.Add($"int {apiName} {value}");
        return true;
    }

    public bool SetFloatStat(string apiName, float value)
    {
        if (!Loaded || !Floats.ContainsKey(apiName))
        {
            return false;
        }

        Floats[apiName] = value;
        Calls.Add($"float {apiName} {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        return true;
    }

    public bool AddToRate(string apiName, float count, double seconds)
    {
        if (!Loaded || !Floats.ContainsKey(apiName))
        {
            return false;
        }

        Floats[apiName] = (float)(count / seconds);
        Calls.Add($"rate {apiName} {count.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}s");
        return true;
    }

    public bool Store()
    {
        if (!Loaded)
        {
            return false;
        }

        Stores++;
        Calls.Add("store");
        return true;
    }

    public bool HasDlc(uint appId)
    {
        Calls.Add($"dlc? {appId}");
        return Dlc.Contains(appId);
    }

    public ulong FindLeaderboard(string name, int sort, int display)
    {
        Calls.Add($"find {name} {sort} {display}");
        if (!Leaderboards.TryGetValue(name, out FakeBoard? board) && MakesLeaderboards)
        {
            board = new FakeBoard(name, sort, display);
            Leaderboards[name] = board;
        }

        return Called(new SteamEvent.LeaderboardFound(board?.Handle ?? 0, board is not null));
    }

    public int SortOf(ulong leaderboard) => Board(leaderboard)?.Sort ?? 0;

    public ulong UploadScore(ulong leaderboard, int score)
    {
        FakeBoard board = Board(leaderboard)!;
        Calls.Add($"upload {board.Name} {score}");
        if (UploadsFail)
        {
            return Called(new SteamEvent.ScoreUploaded(false, leaderboard, score, false, 0, 0));
        }

        int before = board.RankOf(Me);
        bool changed = board.Keep(Me, score);
        return Called(new SteamEvent.ScoreUploaded(true, leaderboard, score, changed, board.RankOf(Me), before));
    }

    public ulong DownloadScores(ulong leaderboard, int request, int start, int end)
    {
        FakeBoard board = Board(leaderboard)!;
        Calls.Add($"download {board.Name} {request} {start} {end}");
        List<SteamScore> ranked = board.Ranked();
        int mine = ranked.FindIndex(score => score.Player == Me);
        List<SteamScore> scores = request switch
        {
            SteamLeaderboardRequest.Global => [.. ranked.Where(score => score.Rank >= start && score.Rank <= end)],
            SteamLeaderboardRequest.AroundUser when mine >= 0 => [.. ranked.Where((_, at) => at >= mine + start && at <= mine + end)],
            SteamLeaderboardRequest.Friends => [.. ranked.Where(score => score.Player == Me || Friends.Contains(score.Player))],
            _ => [],
        };
        return Called(new SteamEvent.ScoresDownloaded(leaderboard, 77, scores.Count) { Scores = scores });
    }

    public int ScoreCount(ulong leaderboard) => Board(leaderboard)?.Ranked().Count ?? 0;

    public bool RequestName(ulong player)
    {
        if (!NamesOnRequest.ContainsKey(player))
        {
            return false;
        }

        Calls.Add($"name? {player}");
        if (!_requested.Contains(player))
        {
            _requested.Add(player);
        }

        return true;
    }

    public string NameOf(ulong player) => Names.TryGetValue(player, out string? name) ? name : "[unknown]";

    public bool BigPicture()
    {
        BigPictureAsked++;
        return InBigPicture;
    }

    public bool ShowKeyboard(int mode, int x, int y, int width, int height)
    {
        if (!ShowsKeyboard)
        {
            return false;
        }

        Calls.Add($"keyboard {mode} {x} {y} {width} {height}");
        return true;
    }

    public void DismissKeyboard() => Calls.Add("dismiss keyboard");

    public int AchievementCount() => Loaded ? Achievements.Count : 0;

    public string AchievementName(int index) =>
        Loaded && index >= 0 && index < Achievements.Count ? Achievements.Keys.ElementAt(index) : string.Empty;

    public string AchievementText(string apiName, string attribute) =>
        attribute == "name" && AchievementNames.TryGetValue(apiName, out string? name) ? name : string.Empty;

    public bool Lock(string apiName)
    {
        if (!Loaded || !Achievements.ContainsKey(apiName))
        {
            return false;
        }

        Achievements[apiName] = false;
        Calls.Add($"lock {apiName}");
        return true;
    }

    public bool ResetAll()
    {
        if (!Loaded || !Resets)
        {
            return false;
        }

        foreach (string name in Achievements.Keys.ToList())
        {
            Achievements[name] = false;
        }

        foreach (string name in Ints.Keys.ToList())
        {
            Ints[name] = 0;
        }

        foreach (string name in Floats.Keys.ToList())
        {
            Floats[name] = 0;
        }

        Calls.Add("reset");
        return true;
    }

    public bool SetPresence(string key, string value)
    {
        if (!TakesPresence)
        {
            return false;
        }

        Calls.Add($"presence {key} {value}");
        int at = Presence.FindIndex(kept => string.Equals(kept.Key, key, StringComparison.OrdinalIgnoreCase));
        if (value.Length == 0)
        {
            if (at >= 0)
            {
                Presence.RemoveAt(at);
            }
        }
        else if (at >= 0)
        {
            Presence[at] = new(key, value);
        }
        else
        {
            Presence.Add(new(key, value));
        }

        return true;
    }

    public void ClearPresence()
    {
        Calls.Add("clear presence");
        Presence.Clear();
    }

    public IReadOnlyList<KeyValuePair<string, string>> PresenceOf(ulong player) => player == Me ? [.. Presence] : [];

    private FakeBoard? Board(ulong leaderboard) => Leaderboards.Values.FirstOrDefault(board => board.Handle == leaderboard);

    /// <summary>A call taken, answered with <paramref name="answer"/> at the next pump; zero where calls aren't taken.</summary>
    private ulong Called(SteamEvent answer)
    {
        if (!TakesCalls)
        {
            return 0;
        }

        ulong call = ++_nextCall;
        _answers.Add(new SteamEvent.CallDone(call, CallsFail ? null : answer));
        return call;
    }
}

/// <summary>A leaderboard as Steamworks has it: its handle, how it sorts and shows its scores, and each player's best, in the order they were first made.</summary>
internal sealed class FakeBoard(string name, int sort, int display)
{
    private static ulong s_next = 500;
    private readonly List<(ulong Player, int Score)> _scores = [];

    public string Name => name;

    public ulong Handle { get; } = ++s_next;

    public int Sort { get; set; } = sort;

    public int Display => display;

    /// <summary>Keeps <paramref name="score"/> as <paramref name="player"/>'s, where it beats their best; whether it did.</summary>
    public bool Keep(ulong player, int score)
    {
        int at = _scores.FindIndex(kept => kept.Player == player);
        if (at >= 0)
        {
            bool better = Sort == SteamLeaderboardSort.Ascending ? score < _scores[at].Score : score > _scores[at].Score;
            if (better)
            {
                _scores[at] = (player, score);
            }

            return better;
        }

        _scores.Add((player, score));
        return true;
    }

    /// <summary>The scores, best first, each with its rank; those alike in the order they were made.</summary>
    public List<SteamScore> Ranked()
    {
        IEnumerable<(ulong Player, int Score)> sorted = Sort == SteamLeaderboardSort.Ascending
            ? _scores.OrderBy(kept => kept.Score)
            : _scores.OrderByDescending(kept => kept.Score);
        return [.. sorted.Select((kept, at) => new SteamScore(kept.Player, at + 1, kept.Score))];
    }

    /// <summary>The rank of <paramref name="player"/>'s best; zero where they have none.</summary>
    public int RankOf(ulong player) => Ranked().FirstOrDefault(score => score.Player == player).Rank;
}

/// <summary>Time as a test moves it.</summary>
internal sealed class FakeClock
{
    public TimeSpan Now { get; set; }

    public void Advance(TimeSpan by) => Now += by;
}
