using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What one build overrides in the game's Player settings without writing back: its Version, Android
/// version code and iOS build number.
/// </summary>
/// <remarks>
/// A build server passes them on the editor's command line (<c>--version 1.4.0</c>,
/// <c>--android-version-code 57</c>, <c>--ios-build-number 57</c>) or in the environment
/// (<see cref="VersionVariable"/>, <see cref="AndroidVersionCodeVariable"/>,
/// <see cref="IOSBuildNumberVariable"/>); the command line wins over the environment, which wins over
/// Player. Each records its source for the build log. <c>--ios-upload</c> sends an App Store Connect
/// build there, and <c>--google-play-upload [track]</c> uploads an Android App Bundle to Google Play,
/// whatever Build Settings say.
/// </remarks>
/// <param name="Version">The Version the build is made with; null for Player's.</param>
/// <param name="VersionFrom">Where it was given: <c>--version</c>, or <see cref="VersionVariable"/>.</param>
/// <param name="AndroidVersionCode">The version code an Android build is made with; null for Player's.</param>
/// <param name="AndroidVersionCodeFrom">Where it was given: <c>--android-version-code</c>, or <see cref="AndroidVersionCodeVariable"/>.</param>
/// <param name="IOSBuildNumber">The build number an iOS build is made with; null for Player's.</param>
/// <param name="IOSBuildNumberFrom">Where it was given: <c>--ios-build-number</c>, or <see cref="IOSBuildNumberVariable"/>.</param>
public sealed record BuildOverrides(string? Version, string? VersionFrom, int? AndroidVersionCode, string? AndroidVersionCodeFrom, int? IOSBuildNumber = null, string? IOSBuildNumberFrom = null)
{
    /// <summary>The environment variable an iOS build's build number is given in.</summary>
    public const string IOSBuildNumberVariable = "ABYSS_IOS_BUILD_NUMBER";

    /// <summary>The command line's switch an iOS build's build number is given with.</summary>
    public const string IOSBuildNumberSwitch = "--ios-build-number";

    /// <summary>The command line's switch that has an iOS build made for App Store Connect and sent there.</summary>
    public const string IOSUploadSwitch = "--ios-upload";

    /// <summary>The command line's switch that has an Android build made an App Bundle and uploaded to a Google Play track.</summary>
    public const string GooglePlayUploadSwitch = "--google-play-upload";

    /// <summary>The environment variable a build's Version is given in.</summary>
    public const string VersionVariable = "ABYSS_VERSION";

    /// <summary>The environment variable an Android build's version code is given in.</summary>
    public const string AndroidVersionCodeVariable = "ABYSS_ANDROID_VERSION_CODE";

    /// <summary>The command line's switch a build's Version is given with.</summary>
    public const string VersionSwitch = "--version";

    /// <summary>The command line's switch an Android build's version code is given with.</summary>
    public const string AndroidVersionCodeSwitch = "--android-version-code";

    /// <summary>Nothing told: the build is made as Player says.</summary>
    public static BuildOverrides None { get; } = new(null, null, null, null);

    /// <summary>Whether an iOS build is made for App Store Connect and sent there, whatever Build Settings say: <see cref="IOSUploadSwitch"/>.</summary>
    public bool IOSUpload { get; init; }

    /// <summary>
    /// The Google Play track an Android build is uploaded to as an App Bundle, whatever Build Settings say:
    /// <see cref="GooglePlayUploadSwitch"/>; null where it is not asked for.
    /// </summary>
    public string? GooglePlayTrack { get; init; }

    /// <summary>
    /// The profile the build is of, whose own fields of Player go over Player's, under what the command line says, and
    /// whose scenes it packs; null for Player's alone and the game's scenes.
    /// </summary>
    public BuildProfile? Profile { get; init; }

    /// <summary>Whether it tells a build nothing past its profile: no Version, number or upload of the command line's or the environment's.</summary>
    public bool SaysNothing => Version is null && AndroidVersionCode is null && IOSBuildNumber is null && !IOSUpload && GooglePlayTrack is null;

    /// <summary>
    /// What a Version and a version code given as text say, each from the switch or the variable
    /// it was given by: a version of whole numbers, <c>major.minor.patch</c>, and a whole number
    /// Google Play takes; null for each not given.
    /// </summary>
    /// <param name="version">The Version as given; null or empty for none.</param>
    /// <param name="code">The version code as given; null or empty for none.</param>
    /// <param name="versionFrom">Where the Version was given.</param>
    /// <param name="codeFrom">Where the version code was given.</param>
    /// <param name="problem">Why one of them, or each, cannot be taken; null where all can.</param>
    /// <param name="buildNumber">The iOS build number as given; null or empty for none.</param>
    /// <param name="buildNumberFrom">Where the iOS build number was given.</param>
    public static BuildOverrides Of(string? version, string? code, string versionFrom, string codeFrom, out string? problem, string? buildNumber = null, string buildNumberFrom = IOSBuildNumberSwitch)
    {
        problem = null;
        string? takenVersion = null;
        int? takenCode = null;

        if (!string.IsNullOrWhiteSpace(version))
        {
            string trimmed = version.Trim();
            if (IsVersion(trimmed))
            {
                takenVersion = trimmed;
            }
            else
            {
                problem = $"{versionFrom} gives the version '{version}', which is not whole numbers between dots, as 1.4.0";
            }
        }

        if (!string.IsNullOrWhiteSpace(code))
        {
            if (int.TryParse(code.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && PlayerSettings.IsAndroidVersionCode(number))
            {
                takenCode = number;
            }
            else
            {
                string refused = $"{codeFrom} gives the version code '{code}', which is not a whole number from 1 to {PlayerSettings.MaxAndroidVersionCode.ToString("N0", CultureInfo.InvariantCulture)}, as Google Play takes";
                problem = problem is null ? refused : $"{problem}; and {refused}";
            }
        }

        int? takenNumber = null;
        if (!string.IsNullOrWhiteSpace(buildNumber))
        {
            if (int.TryParse(buildNumber.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && PlayerSettings.IsIOSBuildNumber(number))
            {
                takenNumber = number;
            }
            else
            {
                string refused = $"{buildNumberFrom} gives the build number '{buildNumber}', which is not a whole number from 1, as App Store Connect takes";
                problem = problem is null ? refused : $"{problem}; and {refused}";
            }
        }

        return new BuildOverrides(takenVersion, takenVersion is null ? null : versionFrom, takenCode, takenCode is null ? null : codeFrom, takenNumber, takenNumber is null ? null : buildNumberFrom);
    }

    /// <summary>What the environment gives: <see cref="VersionVariable"/>, <see cref="AndroidVersionCodeVariable"/> and <see cref="IOSBuildNumberVariable"/>.</summary>
    /// <param name="environment">Reads a variable: <see cref="Environment.GetEnvironmentVariable(string)"/> unless a test says.</param>
    /// <param name="problem">Why one of them, or each, cannot be taken; null where all can.</param>
    public static BuildOverrides FromEnvironment(Func<string, string?> environment, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return Of(environment(VersionVariable), environment(AndroidVersionCodeVariable), VersionVariable, AndroidVersionCodeVariable, out problem, environment(IOSBuildNumberVariable), IOSBuildNumberVariable);
    }

    /// <summary>These, and for what they do not say, <paramref name="under"/>'s: the command line's over the environment's.</summary>
    public BuildOverrides Over(BuildOverrides under)
    {
        ArgumentNullException.ThrowIfNull(under);
        return new BuildOverrides(
            Version ?? under.Version,
            Version is null ? under.VersionFrom : VersionFrom,
            AndroidVersionCode ?? under.AndroidVersionCode,
            AndroidVersionCode is null ? under.AndroidVersionCodeFrom : AndroidVersionCodeFrom,
            IOSBuildNumber ?? under.IOSBuildNumber,
            IOSBuildNumber is null ? under.IOSBuildNumberFrom : IOSBuildNumberFrom)
        {
            IOSUpload = IOSUpload || under.IOSUpload,
            GooglePlayTrack = GooglePlayTrack ?? under.GooglePlayTrack,
            Profile = Profile ?? under.Profile,
        };
    }

    /// <summary>
    /// A game's Player as this build is made with: its file, the profile's fields over it, each image found where it is
    /// now where <paramref name="database"/> is given, and what these say over that.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">The game's assets, which find an image moved; null to take each where Player names it.</param>
    /// <exception cref="FormatException">Player's file is not settings this build reads.</exception>
    /// <exception cref="IOException">Player's file cannot be read.</exception>
    public PlayerSettings PlayerOf(string game, AssetDatabase? database = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        PlayerSettings player = PlayerSettings.Read(game).For(Profile);
        return Applied(database is null ? player : player.Resolved(database));
    }

    /// <summary>A game's Player with what these say over it: its Version, its Android version code and its iOS build number, where they say them.</summary>
    /// <param name="player">The Player read for this build, which is changed and given back; never written.</param>
    public PlayerSettings Applied(PlayerSettings player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (Version is { } version)
        {
            player.Version = version;
        }

        if (AndroidVersionCode is { } code)
        {
            player.AndroidVersionCode = code;
        }

        if (IOSBuildNumber is { } number)
        {
            player.IOSBuildNumber = number;
        }

        return player;
    }

    /// <summary>What they tell the build, for its log: <c>version 1.4.0 from --version</c>; empty for nothing.</summary>
    public string Said() => string.Join(
        ", ",
        new[]
        {
            Version is null ? null : $"version {Version} from {VersionFrom}",
            AndroidVersionCode is null ? null : $"Android version code {AndroidVersionCode.Value.ToString(CultureInfo.InvariantCulture)} from {AndroidVersionCodeFrom}",
            IOSBuildNumber is null ? null : $"iOS build number {IOSBuildNumber.Value.ToString(CultureInfo.InvariantCulture)} from {IOSBuildNumberFrom}",
            IOSUpload ? $"an iOS app sent to App Store Connect from {IOSUploadSwitch}" : null,
            GooglePlayTrack is null ? null : $"an App Bundle uploaded to Google Play's {GooglePlayTrack} track from {GooglePlayUploadSwitch}",
        }.OfType<string>());

    /// <summary>Whether a version is whole numbers between dots, one to four of them.</summary>
    private static bool IsVersion(string version)
    {
        string[] parts = version.Split('.');
        return parts.Length is >= 1 and <= 4 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit) && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }
}
