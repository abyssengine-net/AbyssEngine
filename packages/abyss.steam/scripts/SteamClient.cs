namespace Abyss.Steam;

/// <summary>
/// What the package asks of Steam: Valve's library (<see cref="NativeSteam"/>), or a test's stand-in.
/// Each call is made on the engine thread, and each answers false, zero or null where Steam does.
/// </summary>
internal interface ISteamClient
{
    /// <summary>Why Steam's library could not be loaded; null where it was, or has not been asked for.</summary>
    string? Missing { get; }

    /// <summary>
    /// Whether Steam starts the game again, as <c>SteamAPI_RestartAppIfNecessary</c> answers: true where it was not
    /// started by Steam, and Steam now starts it as <paramref name="appId"/>, so this one quits.
    /// </summary>
    bool RestartThroughSteam(uint appId);

    /// <summary>
    /// Connects to the Steam client running on the computer as the game of <paramref name="appId"/>, as
    /// <c>SteamAPI_InitFlat</c>; null where it did, else Steam's reason.
    /// </summary>
    string? Connect(uint appId);

    /// <summary>Lets go of Steam, as <c>SteamAPI_Shutdown</c>.</summary>
    void Disconnect();

    /// <summary>Adds what Steam has posted since it was last asked to <paramref name="into"/>, oldest first.</summary>
    void Pump(List<SteamEvent> into);

    /// <summary>The player's Steam ID.</summary>
    ulong PlayerId();

    /// <summary>The player's name on Steam.</summary>
    string PlayerName();

    /// <summary>The language the player plays the game in on Steam, by Steam's name for it: <c>english</c>, <c>schinese</c>.</summary>
    string GameLanguage();

    /// <summary>Whether the player has the achievement; false where Steam has no achievement of that API name, or has not loaded them.</summary>
    bool Achievement(string apiName, out bool unlocked);

    /// <summary>Unlocks the achievement, sent with the next <see cref="Store"/>; false where Steam did not.</summary>
    bool Unlock(string apiName);

    /// <summary>Shows the player Steam's popup of progress toward the achievement.</summary>
    bool ShowProgress(string apiName, uint current, uint max);

    /// <summary>A whole-number stat's value.</summary>
    bool IntStat(string apiName, out int value);

    /// <summary>A decimal or average-rate stat's value.</summary>
    bool FloatStat(string apiName, out float value);

    /// <summary>Sets a whole-number stat, sent with the next <see cref="Store"/>.</summary>
    bool SetIntStat(string apiName, int value);

    /// <summary>Sets a decimal stat, sent with the next <see cref="Store"/>.</summary>
    bool SetFloatStat(string apiName, float value);

    /// <summary>Adds to an average-rate stat: <paramref name="count"/> over <paramref name="seconds"/>.</summary>
    bool AddToRate(string apiName, float count, double seconds);

    /// <summary>Sends the stats and achievements set since the last time to Steam, which answers with <see cref="SteamEvent.StatsStored"/>.</summary>
    bool Store();

    /// <summary>Whether the player owns the DLC of <paramref name="appId"/>, and it is installed.</summary>
    bool HasDlc(uint appId);
}

/// <summary>What Steam posted, as the package reads each of its callbacks.</summary>
internal abstract record SteamEvent
{
    private SteamEvent()
    {
    }

    /// <summary>The overlay was shown or hidden: <c>GameOverlayActivated_t</c>.</summary>
    internal sealed record Overlay(bool Shown) : SteamEvent;

    /// <summary>Steam has the player's stats and achievements, or could not get them: <c>UserStatsReceived_t</c>.</summary>
    internal sealed record StatsReceived(ulong Game, int Result, ulong Player) : SteamEvent;

    /// <summary>Steam stored what <see cref="ISteamClient.Store"/> sent, or refused some of it: <c>UserStatsStored_t</c>.</summary>
    internal sealed record StatsStored(ulong Game, int Result) : SteamEvent;

    /// <summary>An achievement was stored as unlocked, or its progress shown, both zero once unlocked: <c>UserAchievementStored_t</c>.</summary>
    internal sealed record AchievementStored(ulong Game, string Name, uint Current, uint Max) : SteamEvent;

    /// <summary>A DLC was bought and installed while the game plays: <c>DlcInstalled_t</c>.</summary>
    internal sealed record DlcInstalled(uint AppId) : SteamEvent;

    /// <summary>The Steam client is closing: <c>SteamShutdown_t</c>.</summary>
    internal sealed record Closing : SteamEvent;
}

/// <summary>Steam's results that the package tells apart (<c>EResult</c>, steamclientpublic.h).</summary>
internal static class SteamResult
{
    /// <summary><c>k_EResultOK</c>.</summary>
    public const int Ok = 1;

    /// <summary><c>k_EResultInvalidParam</c>: a stat stored broke one of its rules in Steamworks, such as going down where it only goes up.</summary>
    public const int InvalidParam = 8;
}
