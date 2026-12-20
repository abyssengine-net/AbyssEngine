using System.Runtime.InteropServices;
using System.Text;

namespace Abyss.Steam;

/// <summary>
/// Steam through Valve's library, the Steamworks API of SDK 1.65 as its C entry points declare it
/// (<c>steam_api.h</c>, <c>steam_api_flat.h</c>): <c>native/win-x64/steam_api64.dll</c>,
/// <c>native/linux-x64/libsteam_api.so</c> and <c>native/osx-arm64/libsteam_api.dylib</c>, which a build
/// puts beside the game's executable.
/// </summary>
/// <remarks>
/// <para>
/// Valve names the library <c>steam_api64</c> on Windows and <c>steam_api</c> elsewhere, so it is loaded
/// by its name on each system rather than imported by one: through the package's own assembly, so the
/// editor's loader for the game's build finds it in Play, and a built game beside its executable. Each
/// entry is called through a pointer to it, which needs nothing of .NET's marshalling, the same compiled
/// ahead of time.
/// </para>
/// <para>
/// Steam's events are read by manual dispatch (<c>SteamAPI_ManualDispatch_*</c>), as the package asks for
/// them each frame, so Steam never calls into .NET: the answers to its calls too, each read as Steam posts
/// that it has one. Every call is made on the engine thread.
/// </para>
/// </remarks>
internal sealed unsafe class NativeSteam : ISteamClient
{
    /// <summary>The interfaces of SDK 1.65 the package uses, as <c>steam_api_flat.h</c> names their accessors.</summary>
    private const string UserVersion = "SteamAPI_SteamUser_v023";
    private const string FriendsVersion = "SteamAPI_SteamFriends_v018";
    private const string AppsVersion = "SteamAPI_SteamApps_v009";
    private const string StatsVersion = "SteamAPI_SteamUserStats_v013";
    private const string UtilsVersion = "SteamAPI_SteamUtils_v011";

    /// <summary><c>SteamErrMsg</c>, steam_api.h: <c>char[1024]</c>.</summary>
    private const int ErrorLength = 1024;

    /// <summary>The most bytes of a call's result read: more than any struct of the calls the package makes, the largest of which is 32.</summary>
    private const int ResultMax = 64;

    /// <summary><c>k_ELeaderboardUploadScoreMethodKeepBest</c>, isteamuserstats.h: Steam keeps the player's best.</summary>
    private const int KeepBest = 1;

    private readonly Dictionary<string, byte[]> _names = new(StringComparer.Ordinal);
    private readonly int _pack = SteamLayout.Here;
    private readonly int[] _message = SteamLayout.Offsets(SteamLayout.Here, SteamEvents.Message);
    private readonly int _entrySize = SteamLayout.SizeOf(SteamLayout.Here, SteamEvents.Entry);

    private nint _library;
    private bool _asked;

    private delegate* unmanaged[Cdecl]<uint, byte> _restartAppIfNecessary;
    private delegate* unmanaged[Cdecl]<byte*, int> _initFlat;
    private delegate* unmanaged[Cdecl]<void> _shutdown;
    private delegate* unmanaged[Cdecl]<void> _dispatchInit;
    private delegate* unmanaged[Cdecl]<int> _pipeOf;
    private delegate* unmanaged[Cdecl]<int, void> _runFrame;
    private delegate* unmanaged[Cdecl]<int, byte*, byte> _nextCallback;
    private delegate* unmanaged[Cdecl]<int, void> _freeLastCallback;
    private delegate* unmanaged[Cdecl]<int, ulong, byte*, int, int, byte*, byte> _callResult;
    private delegate* unmanaged[Cdecl]<nint> _userOf;
    private delegate* unmanaged[Cdecl]<nint> _friendsOf;
    private delegate* unmanaged[Cdecl]<nint> _appsOf;
    private delegate* unmanaged[Cdecl]<nint> _statsOf;
    private delegate* unmanaged[Cdecl]<nint> _utilsOf;
    private delegate* unmanaged[Cdecl]<nint, ulong> _steamId;
    private delegate* unmanaged[Cdecl]<nint, byte*> _personaName;
    private delegate* unmanaged[Cdecl]<nint, byte*> _gameLanguage;
    private delegate* unmanaged[Cdecl]<nint, uint, byte> _dlcInstalled;
    private delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte> _getAchievement;
    private delegate* unmanaged[Cdecl]<nint, byte*, byte> _setAchievement;
    private delegate* unmanaged[Cdecl]<nint, byte*, uint, uint, byte> _indicateProgress;
    private delegate* unmanaged[Cdecl]<nint, byte*, int*, byte> _getStatInt;
    private delegate* unmanaged[Cdecl]<nint, byte*, float*, byte> _getStatFloat;
    private delegate* unmanaged[Cdecl]<nint, byte*, int, byte> _setStatInt;
    private delegate* unmanaged[Cdecl]<nint, byte*, float, byte> _setStatFloat;
    private delegate* unmanaged[Cdecl]<nint, byte*, float, double, byte> _updateAvgRate;
    private delegate* unmanaged[Cdecl]<nint, byte> _storeStats;
    private delegate* unmanaged[Cdecl]<nint, byte*, int, int, ulong> _findOrCreateLeaderboard;
    private delegate* unmanaged[Cdecl]<nint, ulong, int> _leaderboardSort;
    private delegate* unmanaged[Cdecl]<nint, ulong, int, int, int*, int, ulong> _uploadScore;
    private delegate* unmanaged[Cdecl]<nint, ulong, int, int, int, ulong> _downloadEntries;
    private delegate* unmanaged[Cdecl]<nint, ulong, int, byte*, int*, int, byte> _downloadedEntry;
    private delegate* unmanaged[Cdecl]<nint, ulong, int> _entryCount;
    private delegate* unmanaged[Cdecl]<nint, ulong, byte, byte> _requestUserInformation;
    private delegate* unmanaged[Cdecl]<nint, ulong, byte*> _friendName;
    private delegate* unmanaged[Cdecl]<nint, uint> _achievementCount;
    private delegate* unmanaged[Cdecl]<nint, uint, byte*> _achievementName;
    private delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte*> _achievementAttribute;
    private delegate* unmanaged[Cdecl]<nint, byte*, byte> _clearAchievement;
    private delegate* unmanaged[Cdecl]<nint, byte, byte> _resetAllStats;
    private delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte> _setRichPresence;
    private delegate* unmanaged[Cdecl]<nint, void> _clearRichPresence;
    private delegate* unmanaged[Cdecl]<nint, ulong, byte*, byte*> _friendRichPresence;
    private delegate* unmanaged[Cdecl]<nint, ulong, int> _friendRichPresenceCount;
    private delegate* unmanaged[Cdecl]<nint, ulong, int, byte*> _friendRichPresenceKey;
    private delegate* unmanaged[Cdecl]<nint, byte> _bigPicture;
    private delegate* unmanaged[Cdecl]<nint, int, int, int, int, int, byte> _showKeyboard;
    private delegate* unmanaged[Cdecl]<nint, byte> _dismissKeyboard;

    private int _pipe;
    private nint _user;
    private nint _friends;
    private nint _apps;
    private nint _stats;
    private nint _utils;

    /// <summary>The library's name, by which each system's file is found: <c>steam_api64.dll</c> on Windows, <c>libsteam_api.so</c> and <c>libsteam_api.dylib</c> elsewhere.</summary>
    public static string Library => OperatingSystem.IsWindows() ? "steam_api64" : "steam_api";

    /// <inheritdoc/>
    public string? Missing { get; private set; }

    private bool Connected => _stats != 0;

    /// <inheritdoc/>
    public bool RestartThroughSteam(uint appId) => Load() && _restartAppIfNecessary(appId) != 0;

    /// <inheritdoc/>
    public string? Connect(uint appId)
    {
        // Before the library loads, which may read it as it starts: the App ID it connects as, where
        // Steam looks for one when it did not start the game itself (no steam_appid.txt is needed).
        UseAppId(appId);
        if (!Load())
        {
            return Missing;
        }

        byte* error = stackalloc byte[ErrorLength];
        error[0] = 0;
        int result = _initFlat(error);
        if (result != 0)
        {
            string said = Utf8(error);
            string why = result switch
            {
                2 => "Steam isn't running on this computer, or isn't signed in",
                3 => "the Steam client is older than the Steamworks API the package carries; Steam needs updating",
                _ => "Steam refused the game",
            };
            return said.Length > 0 ? $"{why}: {said}" : why;
        }

        _dispatchInit();
        _pipe = _pipeOf();
        _user = _userOf();
        _friends = _friendsOf();
        _apps = _appsOf();
        _stats = _statsOf();
        _utils = _utilsOf();
        if (_user == 0 || _friends == 0 || _apps == 0 || _stats == 0 || _utils == 0)
        {
            Disconnect();
            return "the Steam client has none of the interfaces of SDK 1.65 the package calls; Steam needs updating";
        }

        return null;
    }

    /// <inheritdoc/>
    public void Disconnect()
    {
        if (_library == 0 || _shutdown == null)
        {
            return;
        }

        _shutdown();
        _pipe = 0;
        _user = _friends = _apps = _stats = _utils = 0;
    }

    /// <inheritdoc/>
    public void Pump(List<SteamEvent> into)
    {
        if (!Connected)
        {
            return;
        }

        _runFrame(_pipe);

        // CallbackMsg_t is 24 bytes packed to 8 and 20 packed to 4.
        byte* message = stackalloc byte[32];
        while (_nextCallback(_pipe, message) != 0)
        {
            try
            {
                int callback = *(int*)(message + _message[1]);
                byte* data = *(byte**)(message + _message[2]);
                int size = *(int*)(message + _message[3]);
                if (data == null || size <= 0)
                {
                    continue;
                }

                var posted = new ReadOnlySpan<byte>(data, size);
                if (callback == SteamEvents.CallCompleted)
                {
                    if (Answer(posted) is { } answered)
                    {
                        into.Add(answered);
                    }
                }
                else if (SteamEvents.Read(callback, posted, _pack) is { } read)
                {
                    into.Add(read);
                }
            }
            finally
            {
                // Before the next is asked for, as steam_api.h requires of every callback taken.
                _freeLastCallback(_pipe);
            }
        }
    }

    /// <inheritdoc/>
    public ulong PlayerId() => Connected ? _steamId(_user) : 0;

    /// <inheritdoc/>
    public string PlayerName() => Connected ? Utf8(_personaName(_friends)) : string.Empty;

    /// <inheritdoc/>
    public string GameLanguage() => Connected ? Utf8(_gameLanguage(_apps)) : string.Empty;

    /// <inheritdoc/>
    public bool Achievement(string apiName, out bool unlocked)
    {
        byte achieved = 0;
        bool known = false;
        if (Connected)
        {
            fixed (byte* name = Name(apiName))
            {
                known = _getAchievement(_stats, name, &achieved) != 0;
            }
        }

        unlocked = known && achieved != 0;
        return known;
    }

    /// <inheritdoc/>
    public bool Unlock(string apiName)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _setAchievement(_stats, name) != 0;
        }
    }

    /// <inheritdoc/>
    public bool ShowProgress(string apiName, uint current, uint max)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _indicateProgress(_stats, name, current, max) != 0;
        }
    }

    /// <inheritdoc/>
    public bool IntStat(string apiName, out int value)
    {
        int read = 0;
        bool known = false;
        if (Connected)
        {
            fixed (byte* name = Name(apiName))
            {
                known = _getStatInt(_stats, name, &read) != 0;
            }
        }

        value = read;
        return known;
    }

    /// <inheritdoc/>
    public bool FloatStat(string apiName, out float value)
    {
        float read = 0;
        bool known = false;
        if (Connected)
        {
            fixed (byte* name = Name(apiName))
            {
                known = _getStatFloat(_stats, name, &read) != 0;
            }
        }

        value = read;
        return known;
    }

    /// <inheritdoc/>
    public bool SetIntStat(string apiName, int value)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _setStatInt(_stats, name, value) != 0;
        }
    }

    /// <inheritdoc/>
    public bool SetFloatStat(string apiName, float value)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _setStatFloat(_stats, name, value) != 0;
        }
    }

    /// <inheritdoc/>
    public bool AddToRate(string apiName, float count, double seconds)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _updateAvgRate(_stats, name, count, seconds) != 0;
        }
    }

    /// <inheritdoc/>
    public bool Store() => Connected && _storeStats(_stats) != 0;

    /// <inheritdoc/>
    public bool HasDlc(uint appId) => Connected && _dlcInstalled(_apps, appId) != 0;

    /// <inheritdoc/>
    public ulong FindLeaderboard(string name, int sort, int display)
    {
        if (!Connected)
        {
            return 0;
        }

        fixed (byte* named = Name(name))
        {
            return _findOrCreateLeaderboard(_stats, named, sort, display);
        }
    }

    /// <inheritdoc/>
    public int SortOf(ulong leaderboard) => Connected ? _leaderboardSort(_stats, leaderboard) : 0;

    /// <inheritdoc/>
    public ulong UploadScore(ulong leaderboard, int score) => Connected ? _uploadScore(_stats, leaderboard, KeepBest, score, null, 0) : 0;

    /// <inheritdoc/>
    public ulong DownloadScores(ulong leaderboard, int request, int start, int end) =>
        Connected ? _downloadEntries(_stats, leaderboard, request, start, end) : 0;

    /// <inheritdoc/>
    public int ScoreCount(ulong leaderboard) => Connected ? _entryCount(_stats, leaderboard) : 0;

    /// <inheritdoc/>
    public bool RequestName(ulong player) => Connected && _requestUserInformation(_friends, player, 1) != 0;

    /// <inheritdoc/>
    public string NameOf(ulong player) => Connected ? Utf8(_friendName(_friends, player)) : string.Empty;

    /// <inheritdoc/>
    public bool BigPicture() => Connected && _bigPicture(_utils) != 0;

    /// <inheritdoc/>
    public bool ShowKeyboard(int mode, int x, int y, int width, int height) =>
        Connected && _showKeyboard(_utils, mode, x, y, width, height) != 0;

    /// <inheritdoc/>
    public void DismissKeyboard()
    {
        if (Connected)
        {
            _ = _dismissKeyboard(_utils);
        }
    }

    /// <inheritdoc/>
    public int AchievementCount() => Connected ? (int)Math.Min(_achievementCount(_stats), int.MaxValue) : 0;

    /// <inheritdoc/>
    public string AchievementName(int index) => Connected && index >= 0 ? Utf8(_achievementName(_stats, (uint)index)) : string.Empty;

    /// <inheritdoc/>
    public string AchievementText(string apiName, string attribute)
    {
        if (!Connected)
        {
            return string.Empty;
        }

        fixed (byte* name = Name(apiName))
        fixed (byte* key = Name(attribute))
        {
            return Utf8(_achievementAttribute(_stats, name, key));
        }
    }

    /// <inheritdoc/>
    public bool Lock(string apiName)
    {
        if (!Connected)
        {
            return false;
        }

        fixed (byte* name = Name(apiName))
        {
            return _clearAchievement(_stats, name) != 0;
        }
    }

    /// <inheritdoc/>
    public bool ResetAll() => Connected && _resetAllStats(_stats, 1) != 0;

    /// <inheritdoc/>
    public bool SetPresence(string key, string value)
    {
        if (!Connected)
        {
            return false;
        }

        // A value is made anew each time it changes, so it is not kept as a key is.
        int length = Encoding.UTF8.GetByteCount(value);
        Span<byte> text = length < 1024 ? stackalloc byte[length + 1] : new byte[length + 1];
        Encoding.UTF8.GetBytes(value, text);
        text[length] = 0;
        fixed (byte* named = Name(key))
        fixed (byte* valued = text)
        {
            return _setRichPresence(_friends, named, valued) != 0;
        }
    }

    /// <inheritdoc/>
    public void ClearPresence()
    {
        if (Connected)
        {
            _clearRichPresence(_friends);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<KeyValuePair<string, string>> PresenceOf(ulong player)
    {
        if (!Connected)
        {
            return [];
        }

        int count = _friendRichPresenceCount(_friends, player);
        var presence = new List<KeyValuePair<string, string>>(Math.Max(count, 0));
        for (int index = 0; index < count; index++)
        {
            // Copied before the next call, as each answer is a buffer of Steam's own it writes again.
            string key = Utf8(_friendRichPresenceKey(_friends, player, index));
            if (key.Length > 0)
            {
                fixed (byte* named = Name(key))
                {
                    presence.Add(new(key, Utf8(_friendRichPresence(_friends, player, named))));
                }
            }
        }

        return presence;
    }

    /// <summary>
    /// The answer to a call that a <c>SteamAPICallCompleted_t</c> says Steam has, read from Steam as the struct it names: one of the
    /// package's calls, else null. A download's scores are read here, at once, as Steam keeps them only until it answers the next.
    /// </summary>
    private SteamEvent.CallDone? Answer(ReadOnlySpan<byte> posted)
    {
        if (SteamEvents.Completion(posted, _pack) is not (ulong call, int callback, int size)
            || callback is not (SteamEvents.LeaderboardFound or SteamEvents.ScoresDownloaded or SteamEvents.ScoreUploaded))
        {
            return null;
        }

        if (size <= 0 || size > ResultMax)
        {
            return new SteamEvent.CallDone(call, null);
        }

        byte* result = stackalloc byte[ResultMax];
        byte failed = 0;
        if (_callResult(_pipe, call, result, size, callback, &failed) == 0 || failed != 0)
        {
            return new SteamEvent.CallDone(call, null);
        }

        SteamEvent? read = SteamEvents.Read(callback, new ReadOnlySpan<byte>(result, size), _pack);
        if (read is SteamEvent.ScoresDownloaded downloaded)
        {
            read = downloaded with { Scores = Scores(downloaded.Entries, downloaded.Count) };
        }

        return new SteamEvent.CallDone(call, read);
    }

    /// <summary>The scores of a download, as many as Steam gives of the <paramref name="count"/> it says it has.</summary>
    private List<SteamScore> Scores(ulong entries, int count)
    {
        var scores = new List<SteamScore>(Math.Max(count, 0));
        byte* entry = stackalloc byte[ResultMax];
        for (int index = 0; index < count; index++)
        {
            if (_downloadedEntry(_stats, entries, index, entry, null, 0) != 0)
            {
                scores.Add(SteamEvents.Score(new ReadOnlySpan<byte>(entry, _entrySize), _pack));
            }
        }

        return scores;
    }

    /// <summary>
    /// Sets the App ID the game connects as where Steam reads it (<c>SteamAppId</c> and <c>SteamGameId</c>, which
    /// Steam sets itself for a game it starts). On Windows Steam's library reads the process's environment
    /// (<c>GetEnvironmentVariableA</c>), which .NET sets; on Linux and macOS it reads libc's (<c>getenv</c>), which
    /// .NET does not, so libc's own <c>setenv</c> sets it there too.
    /// </summary>
    private static void UseAppId(uint appId)
    {
        string id = appId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (string name in (string[])["SteamAppId", "SteamGameId"])
        {
            Environment.SetEnvironmentVariable(name, id);
            if (!OperatingSystem.IsWindows())
            {
                LibC.Set(name, id);
            }
        }
    }

    /// <summary>Loads Valve's library and finds each entry the package calls, once; false, and <see cref="Missing"/> said, where it could not.</summary>
    internal bool Load()
    {
        if (_asked)
        {
            return _library != 0;
        }

        _asked = true;
        if (!NativeLibrary.TryLoad(Library, typeof(NativeSteam).Assembly, null, out nint library))
        {
            Missing = $"Valve's Steamworks API, {FileName}, is not beside the game";
            return false;
        }

        List<string> absent = [];
        nint Entry(string name)
        {
            if (!NativeLibrary.TryGetExport(library, name, out nint entry))
            {
                absent.Add(name);
            }

            return entry;
        }

        _restartAppIfNecessary = (delegate* unmanaged[Cdecl]<uint, byte>)Entry("SteamAPI_RestartAppIfNecessary");
        _initFlat = (delegate* unmanaged[Cdecl]<byte*, int>)Entry("SteamAPI_InitFlat");
        _shutdown = (delegate* unmanaged[Cdecl]<void>)Entry("SteamAPI_Shutdown");
        _dispatchInit = (delegate* unmanaged[Cdecl]<void>)Entry("SteamAPI_ManualDispatch_Init");
        _pipeOf = (delegate* unmanaged[Cdecl]<int>)Entry("SteamAPI_GetHSteamPipe");
        _runFrame = (delegate* unmanaged[Cdecl]<int, void>)Entry("SteamAPI_ManualDispatch_RunFrame");
        _nextCallback = (delegate* unmanaged[Cdecl]<int, byte*, byte>)Entry("SteamAPI_ManualDispatch_GetNextCallback");
        _freeLastCallback = (delegate* unmanaged[Cdecl]<int, void>)Entry("SteamAPI_ManualDispatch_FreeLastCallback");
        _callResult = (delegate* unmanaged[Cdecl]<int, ulong, byte*, int, int, byte*, byte>)Entry("SteamAPI_ManualDispatch_GetAPICallResult");
        _userOf = (delegate* unmanaged[Cdecl]<nint>)Entry(UserVersion);
        _friendsOf = (delegate* unmanaged[Cdecl]<nint>)Entry(FriendsVersion);
        _appsOf = (delegate* unmanaged[Cdecl]<nint>)Entry(AppsVersion);
        _statsOf = (delegate* unmanaged[Cdecl]<nint>)Entry(StatsVersion);
        _utilsOf = (delegate* unmanaged[Cdecl]<nint>)Entry(UtilsVersion);
        _steamId = (delegate* unmanaged[Cdecl]<nint, ulong>)Entry("SteamAPI_ISteamUser_GetSteamID");
        _personaName = (delegate* unmanaged[Cdecl]<nint, byte*>)Entry("SteamAPI_ISteamFriends_GetPersonaName");
        _gameLanguage = (delegate* unmanaged[Cdecl]<nint, byte*>)Entry("SteamAPI_ISteamApps_GetCurrentGameLanguage");
        _dlcInstalled = (delegate* unmanaged[Cdecl]<nint, uint, byte>)Entry("SteamAPI_ISteamApps_BIsDlcInstalled");
        _getAchievement = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte>)Entry("SteamAPI_ISteamUserStats_GetAchievement");
        _setAchievement = (delegate* unmanaged[Cdecl]<nint, byte*, byte>)Entry("SteamAPI_ISteamUserStats_SetAchievement");
        _indicateProgress = (delegate* unmanaged[Cdecl]<nint, byte*, uint, uint, byte>)Entry("SteamAPI_ISteamUserStats_IndicateAchievementProgress");
        _getStatInt = (delegate* unmanaged[Cdecl]<nint, byte*, int*, byte>)Entry("SteamAPI_ISteamUserStats_GetStatInt32");
        _getStatFloat = (delegate* unmanaged[Cdecl]<nint, byte*, float*, byte>)Entry("SteamAPI_ISteamUserStats_GetStatFloat");
        _setStatInt = (delegate* unmanaged[Cdecl]<nint, byte*, int, byte>)Entry("SteamAPI_ISteamUserStats_SetStatInt32");
        _setStatFloat = (delegate* unmanaged[Cdecl]<nint, byte*, float, byte>)Entry("SteamAPI_ISteamUserStats_SetStatFloat");
        _updateAvgRate = (delegate* unmanaged[Cdecl]<nint, byte*, float, double, byte>)Entry("SteamAPI_ISteamUserStats_UpdateAvgRateStat");
        _storeStats = (delegate* unmanaged[Cdecl]<nint, byte>)Entry("SteamAPI_ISteamUserStats_StoreStats");
        _findOrCreateLeaderboard = (delegate* unmanaged[Cdecl]<nint, byte*, int, int, ulong>)Entry("SteamAPI_ISteamUserStats_FindOrCreateLeaderboard");
        _leaderboardSort = (delegate* unmanaged[Cdecl]<nint, ulong, int>)Entry("SteamAPI_ISteamUserStats_GetLeaderboardSortMethod");
        _uploadScore = (delegate* unmanaged[Cdecl]<nint, ulong, int, int, int*, int, ulong>)Entry("SteamAPI_ISteamUserStats_UploadLeaderboardScore");
        _downloadEntries = (delegate* unmanaged[Cdecl]<nint, ulong, int, int, int, ulong>)Entry("SteamAPI_ISteamUserStats_DownloadLeaderboardEntries");
        _downloadedEntry = (delegate* unmanaged[Cdecl]<nint, ulong, int, byte*, int*, int, byte>)Entry("SteamAPI_ISteamUserStats_GetDownloadedLeaderboardEntry");
        _entryCount = (delegate* unmanaged[Cdecl]<nint, ulong, int>)Entry("SteamAPI_ISteamUserStats_GetLeaderboardEntryCount");
        _requestUserInformation = (delegate* unmanaged[Cdecl]<nint, ulong, byte, byte>)Entry("SteamAPI_ISteamFriends_RequestUserInformation");
        _friendName = (delegate* unmanaged[Cdecl]<nint, ulong, byte*>)Entry("SteamAPI_ISteamFriends_GetFriendPersonaName");
        _achievementCount = (delegate* unmanaged[Cdecl]<nint, uint>)Entry("SteamAPI_ISteamUserStats_GetNumAchievements");
        _achievementName = (delegate* unmanaged[Cdecl]<nint, uint, byte*>)Entry("SteamAPI_ISteamUserStats_GetAchievementName");
        _achievementAttribute = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte*>)Entry("SteamAPI_ISteamUserStats_GetAchievementDisplayAttribute");
        _clearAchievement = (delegate* unmanaged[Cdecl]<nint, byte*, byte>)Entry("SteamAPI_ISteamUserStats_ClearAchievement");
        _resetAllStats = (delegate* unmanaged[Cdecl]<nint, byte, byte>)Entry("SteamAPI_ISteamUserStats_ResetAllStats");
        _setRichPresence = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte>)Entry("SteamAPI_ISteamFriends_SetRichPresence");
        _clearRichPresence = (delegate* unmanaged[Cdecl]<nint, void>)Entry("SteamAPI_ISteamFriends_ClearRichPresence");
        _friendRichPresence = (delegate* unmanaged[Cdecl]<nint, ulong, byte*, byte*>)Entry("SteamAPI_ISteamFriends_GetFriendRichPresence");
        _friendRichPresenceCount = (delegate* unmanaged[Cdecl]<nint, ulong, int>)Entry("SteamAPI_ISteamFriends_GetFriendRichPresenceKeyCount");
        _friendRichPresenceKey = (delegate* unmanaged[Cdecl]<nint, ulong, int, byte*>)Entry("SteamAPI_ISteamFriends_GetFriendRichPresenceKeyByIndex");
        _bigPicture = (delegate* unmanaged[Cdecl]<nint, byte>)Entry("SteamAPI_ISteamUtils_IsSteamInBigPictureMode");
        _showKeyboard = (delegate* unmanaged[Cdecl]<nint, int, int, int, int, int, byte>)Entry("SteamAPI_ISteamUtils_ShowFloatingGamepadTextInput");
        _dismissKeyboard = (delegate* unmanaged[Cdecl]<nint, byte>)Entry("SteamAPI_ISteamUtils_DismissFloatingGamepadTextInput");

        if (absent.Count > 0)
        {
            Missing = $"{FileName} is not the Steamworks API of SDK 1.65, having no {string.Join(", ", absent)}";
            return false;
        }

        _library = library;
        return true;
    }

    private static string FileName => OperatingSystem.IsWindows() ? "steam_api64.dll" : OperatingSystem.IsMacOS() ? "libsteam_api.dylib" : "libsteam_api.so";

    /// <summary>An API name as Steam takes it, UTF-8 ending in a zero, made once for each.</summary>
    private byte[] Name(string apiName)
    {
        if (!_names.TryGetValue(apiName, out byte[]? bytes))
        {
            bytes = new byte[Encoding.UTF8.GetByteCount(apiName) + 1];
            Encoding.UTF8.GetBytes(apiName, bytes);
            _names[apiName] = bytes;
        }

        return bytes;
    }

    private static string Utf8(byte* text) => text == null ? string.Empty : Marshal.PtrToStringUTF8((nint)text) ?? string.Empty;

    /// <summary>libc's <c>setenv</c>, on Linux and macOS: the environment Steam's library reads there.</summary>
    private static class LibC
    {
        private static readonly delegate* unmanaged<byte*, byte*, int, int> s_setenv = Find();

        /// <summary>Sets <paramref name="name"/> to <paramref name="value"/> in libc's environment, where it could be found.</summary>
        public static void Set(string name, string value)
        {
            if (s_setenv == null)
            {
                return;
            }

            byte[] named = Encoding.UTF8.GetBytes(name + "\0");
            byte[] valued = Encoding.UTF8.GetBytes(value + "\0");
            fixed (byte* n = named)
            fixed (byte* v = valued)
            {
                _ = s_setenv(n, v, 1);
            }
        }

        // By the file's own name: "libc" alone is a linker script on Linux, which nothing can load.
        private static delegate* unmanaged<byte*, byte*, int, int> Find() =>
            NativeLibrary.TryLoad(OperatingSystem.IsMacOS() ? "/usr/lib/libSystem.B.dylib" : "libc.so.6", out nint libc)
            && NativeLibrary.TryGetExport(libc, "setenv", out nint setenv)
                ? (delegate* unmanaged<byte*, byte*, int, int>)setenv
                : null;
    }
}
