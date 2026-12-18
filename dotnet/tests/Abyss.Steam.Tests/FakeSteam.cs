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
    }

    public ulong PlayerId() => 76561197960287930;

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
}

/// <summary>Time as a test moves it.</summary>
internal sealed class FakeClock
{
    public TimeSpan Now { get; set; }

    public void Advance(TimeSpan by) => Now += by;
}
