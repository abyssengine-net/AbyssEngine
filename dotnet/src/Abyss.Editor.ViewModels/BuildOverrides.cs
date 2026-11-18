using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What one build is told past what the game's Player says, and never writes back: its Version, and
/// its Android version code. A build server gives them on the editor's command line —
/// <c>--version 1.4.0</c>, <c>--android-version-code 57</c> — or in the environment,
/// <see cref="VersionVariable"/> and <see cref="AndroidVersionCodeVariable"/>; the command line first,
/// then the environment, then Player. Each says where it came from, for the build's log.
/// </summary>
/// <param name="Version">The Version the build is made with; null for Player's.</param>
/// <param name="VersionFrom">Where it was given: <c>--version</c>, or <see cref="VersionVariable"/>.</param>
/// <param name="AndroidVersionCode">The version code an Android build is made with; null for Player's.</param>
/// <param name="AndroidVersionCodeFrom">Where it was given: <c>--android-version-code</c>, or <see cref="AndroidVersionCodeVariable"/>.</param>
public sealed record BuildOverrides(string? Version, string? VersionFrom, int? AndroidVersionCode, string? AndroidVersionCodeFrom)
{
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

    /// <summary>Whether it tells a build nothing.</summary>
    public bool SaysNothing => Version is null && AndroidVersionCode is null;

    /// <summary>
    /// What a Version and a version code given as text say, each from the switch or the variable
    /// it was given by: a version of whole numbers, <c>major.minor.patch</c>, and a whole number
    /// Google Play takes; null for each not given.
    /// </summary>
    /// <param name="version">The Version as given; null or empty for none.</param>
    /// <param name="code">The version code as given; null or empty for none.</param>
    /// <param name="versionFrom">Where the Version was given.</param>
    /// <param name="codeFrom">Where the version code was given.</param>
    /// <param name="problem">Why one of them, or each, cannot be taken; null where both can.</param>
    public static BuildOverrides Of(string? version, string? code, string versionFrom, string codeFrom, out string? problem)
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

        return new BuildOverrides(takenVersion, takenVersion is null ? null : versionFrom, takenCode, takenCode is null ? null : codeFrom);
    }

    /// <summary>What the environment gives: <see cref="VersionVariable"/> and <see cref="AndroidVersionCodeVariable"/>.</summary>
    /// <param name="environment">Reads a variable: <see cref="Environment.GetEnvironmentVariable(string)"/> unless a test says.</param>
    /// <param name="problem">Why one of them cannot be taken; null where both can.</param>
    public static BuildOverrides FromEnvironment(Func<string, string?> environment, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return Of(environment(VersionVariable), environment(AndroidVersionCodeVariable), VersionVariable, AndroidVersionCodeVariable, out problem);
    }

    /// <summary>These, and for what they do not say, <paramref name="under"/>'s: the command line's over the environment's.</summary>
    public BuildOverrides Over(BuildOverrides under)
    {
        ArgumentNullException.ThrowIfNull(under);
        return new BuildOverrides(
            Version ?? under.Version,
            Version is null ? under.VersionFrom : VersionFrom,
            AndroidVersionCode ?? under.AndroidVersionCode,
            AndroidVersionCode is null ? under.AndroidVersionCodeFrom : AndroidVersionCodeFrom);
    }

    /// <summary>A game's Player as this build is made with: its Version and its Android version code as these say, where they say them.</summary>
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

        return player;
    }

    /// <summary>What they tell the build, for its log: <c>version 1.4.0 from --version</c>; empty for nothing.</summary>
    public string Said() => string.Join(
        ", ",
        new[]
        {
            Version is null ? null : $"version {Version} from {VersionFrom}",
            AndroidVersionCode is null ? null : $"Android version code {AndroidVersionCode.Value.ToString(CultureInfo.InvariantCulture)} from {AndroidVersionCodeFrom}",
        }.OfType<string>());

    /// <summary>Whether a version is whole numbers between dots, one to four of them.</summary>
    private static bool IsVersion(string version)
    {
        string[] parts = version.Split('.');
        return parts.Length is >= 1 and <= 4 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit) && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }
}
