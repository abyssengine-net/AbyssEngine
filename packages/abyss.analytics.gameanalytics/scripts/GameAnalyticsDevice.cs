using System.Globalization;
using System.Text.RegularExpressions;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>What GameAnalytics is told of the device each event was sent from.</summary>
/// <param name="Platform">GameAnalytics' name of the platform: <c>android</c>.</param>
/// <param name="OsVersion">The system and its version, as GameAnalytics takes them: <c>android 14</c>.</param>
/// <param name="Manufacturer">Who made the device, or <c>unknown</c>.</param>
/// <param name="Model">The device's model, or <c>unknown</c>.</param>
internal sealed partial record GameAnalyticsDevice(string Platform, string OsVersion, string Manufacturer, string Model)
{
    /// <summary>What is sent where the platform does not say.</summary>
    internal const string Unknown = "unknown";

    /// <summary>How long a manufacturer's or a model's name may be.</summary>
    private const int MostNameLength = 64;

    /// <summary>The platform the game runs on, as the keys of Project Settings name it.</summary>
    /// <param name="web">Whether it runs in a browser.</param>
    internal static GameAnalyticsPlatform PlatformHere(bool web) =>
        web ? GameAnalyticsPlatform.Web
        : OperatingSystem.IsAndroid() ? GameAnalyticsPlatform.Android
        : OperatingSystem.IsIOS() ? GameAnalyticsPlatform.IOS
        : OperatingSystem.IsMacOS() ? GameAnalyticsPlatform.MacOS
        : OperatingSystem.IsWindows() ? GameAnalyticsPlatform.Windows
        : GameAnalyticsPlatform.Linux;

    /// <summary>A phone with Android: its version and names as Android gives them; null for one it did not.</summary>
    internal static GameAnalyticsDevice Android(string? release, string? manufacturer, string? model) =>
        new("android", "android " + Version(release), Name(manufacturer), Name(model));

    /// <summary>An iPhone or an iPad: its version and model as iOS gives them; null for one it did not.</summary>
    internal static GameAnalyticsDevice Ios(string? version, string? model) =>
        new("ios", "ios " + Version(version), "apple", Name(model));

    /// <summary>A browser: the system it runs on as its page's script reads it, <c>windows 10.0</c>; null, or one GameAnalytics would refuse, for none.</summary>
    internal static GameAnalyticsDevice Browser(string? system) =>
        new("webgl", system is not null && BrowserSystem().IsMatch(system) ? system : "webgl 0", Unknown, Unknown);

    /// <summary>A computer: its system's version as .NET gives it, as no system names its maker and model alike.</summary>
    internal static GameAnalyticsDevice Desktop(GameAnalyticsPlatform platform, Version version) => platform switch
    {
        GameAnalyticsPlatform.MacOS => new("mac_osx", "mac_osx " + Version(version), "apple", Unknown),
        GameAnalyticsPlatform.Windows => new("windows", "windows " + Version(version), Unknown, Unknown),
        _ => new("linux", "linux " + Version(version), Unknown, Unknown),
    };

    /// <summary>A version as GameAnalytics takes it: at most three numbers of at most five digits, <c>0</c> where there is none.</summary>
    internal static string Version(string? text)
    {
        Match found = VersionPrefix().Match(text ?? string.Empty);
        return found.Success ? found.Value : "0";
    }

    /// <summary>A version of .NET's as GameAnalytics takes it: its first three numbers.</summary>
    internal static string Version(Version version)
    {
        IEnumerable<int> parts = new[] { version.Major, version.Minor, version.Build }.Where(part => part >= 0);
        return Version(string.Join('.', parts.Select(part => part.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>A maker's or a model's name as GameAnalytics takes it: at most 64 long, <c>unknown</c> where there is none.</summary>
    internal static string Name(string? text)
    {
        string name = (text ?? string.Empty).Trim();
        return name.Length == 0 ? Unknown : name.Length > MostNameLength ? name[..MostNameLength] : name;
    }

    [GeneratedRegex(@"^[0-9]{1,5}(\.[0-9]{1,5}){0,2}")]
    private static partial Regex VersionPrefix();

    [GeneratedRegex(@"^(windows|mac_osx|ios|android|linux|webgl) [0-9]{1,5}(\.[0-9]{1,5}){0,2}$")]
    private static partial Regex BrowserSystem();
}
