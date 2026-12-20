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

    /// <summary>How many achievements the app has in Steamworks, as <c>GetNumAchievements</c>; zero until Steam has loaded them.</summary>
    int AchievementCount();

    /// <summary>The API name of the achievement at <paramref name="index"/>, from zero up to <see cref="AchievementCount"/>.</summary>
    string AchievementName(int index);

    /// <summary>What the player reads of the achievement in the game's language, its <c>name</c> or its <c>desc</c>, as <c>GetAchievementDisplayAttribute</c>.</summary>
    string AchievementText(string apiName, string attribute);

    /// <summary>Locks the achievement again, sent with the next <see cref="Store"/>, as <c>ClearAchievement</c>; false where Steam did not.</summary>
    bool Lock(string apiName);

    /// <summary>Sets every stat back to its default and locks every achievement, as <c>ResetAllStats</c> with achievements, which sends it to Steam itself.</summary>
    bool ResetAll();

    /// <summary>Sets the player's rich presence of <paramref name="key"/> to <paramref name="value"/>, as <c>SetRichPresence</c>; an empty value takes the key away. False where Steam did not take it.</summary>
    bool SetPresence(string key, string value);

    /// <summary>Takes away all of the player's rich presence, as <c>ClearRichPresence</c>.</summary>
    void ClearPresence();

    /// <summary>The rich presence of the player of <paramref name="player"/> as Steam has it, each key and its value.</summary>
    IReadOnlyList<KeyValuePair<string, string>> PresenceOf(ulong player);

    /// <summary>
    /// Asks Steam for the leaderboard of <paramref name="name"/>, made with <paramref name="sort"/> and <paramref name="display"/>
    /// where the app has none, as <c>FindOrCreateLeaderboard</c>; the call, answered with <see cref="SteamEvent.LeaderboardFound"/>,
    /// or zero where Steam did not take it.
    /// </summary>
    /// <param name="name">The leaderboard's name in Steamworks.</param>
    /// <param name="sort">Which score Steam ranks first: <see cref="SteamLeaderboardSort"/>.</param>
    /// <param name="display">How the Steam Community shows its scores: <see cref="SteamLeaderboardDisplay"/>.</param>
    ulong FindLeaderboard(string name, int sort, int display);

    /// <summary>Which score Steam ranks first on the leaderboard of <paramref name="leaderboard"/>: <see cref="SteamLeaderboardSort"/>.</summary>
    int SortOf(ulong leaderboard);

    /// <summary>
    /// Sends <paramref name="score"/> as the player's on the leaderboard of <paramref name="leaderboard"/>, kept where it beats their
    /// best there, as <c>UploadLeaderboardScore</c> keeping the best; the call, answered with <see cref="SteamEvent.ScoreUploaded"/>,
    /// or zero where Steam did not take it.
    /// </summary>
    ulong UploadScore(ulong leaderboard, int score);

    /// <summary>
    /// Asks Steam for the scores of the leaderboard of <paramref name="leaderboard"/>, as <c>DownloadLeaderboardEntries</c>; the call,
    /// answered with <see cref="SteamEvent.ScoresDownloaded"/> holding the scores, or zero where Steam did not take it.
    /// </summary>
    /// <param name="leaderboard">The leaderboard.</param>
    /// <param name="request">Whose scores: <see cref="SteamLeaderboardRequest"/>.</param>
    /// <param name="start">The first rank, or for the player's own, how many before theirs, as a number below zero.</param>
    /// <param name="end">The last rank, or for the player's own, how many after theirs.</param>
    ulong DownloadScores(ulong leaderboard, int request, int start, int end);

    /// <summary>How many scores the leaderboard of <paramref name="leaderboard"/> has, as of the last that Steam was asked of it.</summary>
    int ScoreCount(ulong leaderboard);

    /// <summary>
    /// Asks Steam for the name of the player of <paramref name="player"/>, as <c>RequestUserInformation</c>: true where it is asking,
    /// and posts <see cref="SteamEvent.PersonaChanged"/> once it has it; false where it has it already.
    /// </summary>
    bool RequestName(ulong player);

    /// <summary>The name on Steam of the player of <paramref name="player"/>, as far as Steam knows it.</summary>
    string NameOf(ulong player);

    /// <summary>
    /// Whether Steam and its overlay run in Big Picture, as <c>IsSteamInBigPictureMode</c>: on a Steam Deck in its Gaming
    /// Mode, or a television, where the player most likely holds a gamepad.
    /// </summary>
    bool BigPicture();

    /// <summary>
    /// Shows Steam's floating keyboard over the game, which types into it as the system's keys, placed to leave the field
    /// at <paramref name="x"/> and <paramref name="y"/>, <paramref name="width"/> by <paramref name="height"/> pixels of the
    /// game's window, in view; as <c>ShowFloatingGamepadTextInput</c>. False where Steam did not show it.
    /// </summary>
    /// <param name="mode">Its keys: <see cref="SteamKeyboardMode"/>.</param>
    /// <param name="x">The field's left, from the window's.</param>
    /// <param name="y">The field's top, from the window's.</param>
    /// <param name="width">The field's width.</param>
    /// <param name="height">The field's height.</param>
    bool ShowKeyboard(int mode, int x, int y, int width, int height);

    /// <summary>Takes Steam's floating keyboard away, as <c>DismissFloatingGamepadTextInput</c>.</summary>
    void DismissKeyboard();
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

    /// <summary>What Steam knows of a player changed, their name among it: <c>PersonaStateChange_t</c>.</summary>
    internal sealed record PersonaChanged(ulong Player) : SteamEvent;

    /// <summary>
    /// Steam answered the call of <paramref name="Call"/>: <c>SteamAPICallCompleted_t</c>, with what the call gave,
    /// read from its own struct; null where the call failed.
    /// </summary>
    internal sealed record CallDone(ulong Call, SteamEvent? Result) : SteamEvent;

    /// <summary>What <see cref="ISteamClient.FindLeaderboard"/> found: <c>LeaderboardFindResult_t</c>.</summary>
    internal sealed record LeaderboardFound(ulong Leaderboard, bool Found) : SteamEvent;

    /// <summary>
    /// What <see cref="ISteamClient.DownloadScores"/> downloaded: <c>LeaderboardScoresDownloaded_t</c>, its scores read at once,
    /// as Steam keeps them only until the next download is answered.
    /// </summary>
    internal sealed record ScoresDownloaded(ulong Leaderboard, ulong Entries, int Count) : SteamEvent
    {
        /// <summary>The scores, as Steam ranked them.</summary>
        public IReadOnlyList<SteamScore> Scores { get; init; } = [];
    }

    /// <summary>How an <see cref="ISteamClient.UploadScore"/> went: <c>LeaderboardScoreUploaded_t</c>.</summary>
    internal sealed record ScoreUploaded(bool Success, ulong Leaderboard, int Score, bool Changed, int Rank, int PreviousRank) : SteamEvent;

    /// <summary>Steam's floating keyboard closed, by the player or by the game: <c>FloatingGamepadTextInputDismissed_t</c>.</summary>
    internal sealed record KeyboardClosed : SteamEvent;
}

/// <summary>The keys Steam's floating keyboard shows: <c>EFloatingGamepadTextInputMode</c>, isteamutils.h.</summary>
internal static class SteamKeyboardMode
{
    /// <summary><c>k_EFloatingGamepadTextInputModeModeSingleLine</c>: letters, Enter closing it.</summary>
    public const int SingleLine = 0;

    /// <summary><c>k_EFloatingGamepadTextInputModeModeEmail</c>: an email address's, Enter closing it.</summary>
    public const int Email = 2;

    /// <summary><c>k_EFloatingGamepadTextInputModeModeNumeric</c>: digits, Enter closing it.</summary>
    public const int Numeric = 3;
}

/// <summary>A score on one of Steam's leaderboards, as a download gives it: <c>LeaderboardEntry_t</c>.</summary>
/// <param name="Player">The Steam ID of the player who made it.</param>
/// <param name="Rank">Its place on the whole leaderboard, from 1.</param>
/// <param name="Score">The score.</param>
internal readonly record struct SteamScore(ulong Player, int Rank, int Score);

/// <summary>Which score a Steam leaderboard ranks first: <c>ELeaderboardSortMethod</c>, isteamuserstats.h.</summary>
internal static class SteamLeaderboardSort
{
    /// <summary><c>k_ELeaderboardSortMethodAscending</c>: the lowest.</summary>
    public const int Ascending = 1;

    /// <summary><c>k_ELeaderboardSortMethodDescending</c>: the highest.</summary>
    public const int Descending = 2;
}

/// <summary>How the Steam Community shows a leaderboard's scores: <c>ELeaderboardDisplayType</c>, isteamuserstats.h.</summary>
internal static class SteamLeaderboardDisplay
{
    /// <summary><c>k_ELeaderboardDisplayTypeNumeric</c>.</summary>
    public const int Numeric = 1;

    /// <summary><c>k_ELeaderboardDisplayTypeTimeSeconds</c>.</summary>
    public const int Seconds = 2;

    /// <summary><c>k_ELeaderboardDisplayTypeTimeMilliSeconds</c>.</summary>
    public const int Milliseconds = 3;
}

/// <summary>Whose scores a download asks for: <c>ELeaderboardDataRequest</c>, isteamuserstats.h.</summary>
internal static class SteamLeaderboardRequest
{
    /// <summary><c>k_ELeaderboardDataRequestGlobal</c>: by rank, from the first to the last given.</summary>
    public const int Global = 0;

    /// <summary><c>k_ELeaderboardDataRequestGlobalAroundUser</c>: around the player's own.</summary>
    public const int AroundUser = 1;

    /// <summary><c>k_ELeaderboardDataRequestFriends</c>: the player's friends' and their own, the range not read.</summary>
    public const int Friends = 2;
}

/// <summary>Steam's results that the package tells apart (<c>EResult</c>, steamclientpublic.h).</summary>
internal static class SteamResult
{
    /// <summary><c>k_EResultOK</c>.</summary>
    public const int Ok = 1;

    /// <summary><c>k_EResultInvalidParam</c>: a stat stored broke one of its rules in Steamworks, such as going down where it only goes up.</summary>
    public const int InvalidParam = 8;
}
