using Abyss.Core;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// The keys the game sends to GameAnalytics with: Project Settings > Analytics > GameAnalytics, kept
/// in <c>settings/analytics-gameanalytics.json</c>.
/// </summary>
[ProjectSettings("GameAnalytics", Parent = typeof(AnalyticsSettings))]
public sealed partial class GameAnalyticsSettings
{
    /// <summary>The keys of each platform's game in GameAnalytics; a platform not listed sends nothing to it.</summary>
    [Tooltip("The game key and secret key of each platform's game in GameAnalytics, from the game's Settings > Game information. A platform not listed sends nothing to GameAnalytics.")]
    public List<GameAnalyticsKeys> Keys { get; set; } = [];
}

/// <summary>The keys of one platform's game in GameAnalytics.</summary>
public sealed partial class GameAnalyticsKeys
{
    /// <summary>The platform the game sends from with these keys.</summary>
    [Unique]
    [Tooltip("The platform the game sends from with these keys.")]
    public GameAnalyticsPlatform Platform { get; set; }

    /// <summary>The game's key in GameAnalytics: 32 letters and digits.</summary>
    [Required]
    [Tooltip("The game key, 32 letters and digits.")]
    public string GameKey { get; set; } = string.Empty;

    /// <summary>The game's secret key in GameAnalytics, which signs what is sent: 40 letters and digits.</summary>
    [Required]
    [Tooltip("The secret key, 40 letters and digits.")]
    public string SecretKey { get; set; } = string.Empty;
}

/// <summary>A platform the game sends to GameAnalytics from, each a game of its own there.</summary>
public enum GameAnalyticsPlatform
{
    /// <summary>Windows, and the editor on it.</summary>
    Windows,

    /// <summary>macOS, and the editor on it.</summary>
    MacOS,

    /// <summary>Linux, and the editor on it.</summary>
    Linux,

    /// <summary>Android's phones and tablets.</summary>
    Android,

    /// <summary>iPhones and iPads.</summary>
    IOS,

    /// <summary>A browser.</summary>
    Web,
}

/// <summary>What GameAnalytics refuses of the keys, said beside each.</summary>
internal sealed class GameAnalyticsRules : SettingsRules<GameAnalyticsSettings>
{
    /// <summary>How long a game key is.</summary>
    internal const int GameKeyLength = 32;

    /// <summary>How long a secret key is.</summary>
    internal const int SecretKeyLength = 40;

    /// <inheritdoc/>
    public override void Check(GameAnalyticsSettings settings, SettingsProblems problems)
    {
        foreach (GameAnalyticsKeys keys in settings.Keys)
        {
            if (keys.GameKey.Length > 0 && !IsKey(keys.GameKey, GameKeyLength))
            {
                problems.Add(keys, nameof(GameAnalyticsKeys.GameKey), $"A game key is {GameKeyLength} letters and digits.");
            }

            if (keys.SecretKey.Length > 0 && !IsKey(keys.SecretKey, SecretKeyLength))
            {
                problems.Add(keys, nameof(GameAnalyticsKeys.SecretKey), $"A secret key is {SecretKeyLength} letters and digits.");
            }
        }
    }

    /// <summary>The keys the game sends from <paramref name="platform"/> with; null, and why, where there are none GameAnalytics would take.</summary>
    internal static GameAnalyticsKeys? KeysFor(GameAnalyticsSettings settings, GameAnalyticsPlatform platform, out string? why)
    {
        GameAnalyticsKeys? keys = settings.Keys.FirstOrDefault(each => each.Platform == platform);
        why = keys is null
            ? $"Project Settings > Analytics > GameAnalytics has no keys for {platform}"
            : !IsKey(keys.GameKey, GameKeyLength) || !IsKey(keys.SecretKey, SecretKeyLength)
                ? $"the keys of {platform} in Project Settings > Analytics > GameAnalytics are not GameAnalytics' keys"
                : null;
        return why is null ? keys : null;
    }

    /// <summary>Whether <paramref name="key"/> is <paramref name="length"/> letters and digits, as GameAnalytics makes its keys.</summary>
    internal static bool IsKey(string key, int length) => key.Length == length && key.All(char.IsAsciiLetterOrDigit);
}
