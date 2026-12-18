using System.Text;
using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam;

/// <summary>
/// The game on Steam, Project Settings > Steam: its App ID, whether a build is always started by Steam, the
/// stats and DLC it has there, each a key in the game's code, and the stat each achievement's steps are
/// counted in. Kept in <c>settings/steam.json</c>, which a built game carries.
/// </summary>
/// <remarks>
/// The achievements themselves are Project Settings > Achievements', which Steam keeps by each one's ID as
/// its API Name in Steamworks.
/// </remarks>
[ProjectSettings("Steam")]
public sealed partial class SteamSettings
{
    /// <summary>The game's App ID in Steamworks; Valve's Spacewar, 480, tries Steam out before the game has its own. Zero plays without Steam.</summary>
    [Tooltip("The game's App ID in Steamworks. 480 is Valve's Spacewar, for trying Steam before the game has its own.")]
    public uint AppId { get; set; }

    /// <summary>
    /// Whether a build opened outside Steam closes and is opened again by Steam, so Steam always knows the
    /// player and shows its overlay. A build the editor starts, or one beside a <c>steam_appid.txt</c>, plays as it is.
    /// </summary>
    [Tooltip("A build opened outside Steam closes, and Steam opens it again. One the editor starts plays as it is.")]
    public bool StartThroughSteam { get; set; } = true;

    /// <summary>The game's stats, each a key of <c>SteamStats</c> in the game's code.</summary>
    [Keys("SteamStats", typeof(SteamStatKey))]
    [Tooltip("The game's stats, as Steamworks has them: each a key of SteamStats in your code.")]
    public List<SteamStatDefinition> Stats { get; set; } = [];

    /// <summary>The game's DLC, each a key of <c>SteamDlc</c> in the game's code.</summary>
    [Keys("SteamDlc", typeof(SteamDlcKey))]
    [Tooltip("The game's DLC, each by its own App ID: a key of SteamDlc in your code.")]
    public List<SteamDlcDefinition> Dlc { get; set; } = [];

    /// <summary>
    /// The stat each achievement with steps is counted in, as Steamworks has it as the achievement's Progress
    /// Stat: what <see cref="PlayerAchievements.SetProgress"/> sets on Steam. One not listed is unlocked by its
    /// last step, with no count kept on Steam.
    /// </summary>
    [Tooltip("The stat each achievement's steps are counted in on Steam, its Progress Stat in Steamworks. SetProgress sets it.")]
    public List<SteamProgressStat> Progress { get; set; } = [];

    /// <summary>The stat named <paramref name="stat"/>, or null where none is.</summary>
    public SteamStatDefinition? Of(SteamStatKey stat) =>
        Stats.FirstOrDefault(defined => string.Equals(defined.Name, stat.Name, StringComparison.Ordinal));

    /// <summary>The DLC named <paramref name="dlc"/>, or null where none is.</summary>
    public SteamDlcDefinition? Of(SteamDlcKey dlc) =>
        Dlc.FirstOrDefault(defined => string.Equals(defined.Name, dlc.Name, StringComparison.Ordinal));

    /// <summary>The stat <paramref name="achievement"/>'s steps are counted in, or null where none is.</summary>
    public SteamStatKey? ProgressOf(AchievementKey achievement) =>
        Progress.FirstOrDefault(counted => string.Equals(counted.Achievement.Name, achievement.Name, StringComparison.Ordinal))?.Stat;
}

/// <summary>A stat of Project Settings > Steam as code names it: <c>SteamStats.Kills</c>.</summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct SteamStatKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>A DLC of Project Settings > Steam as code names it: <c>SteamDlc.Soundtrack</c>.</summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct SteamDlcKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>A stat of the game, as Project Settings > Steam lists it.</summary>
public sealed partial class SteamStatDefinition
{
    /// <summary>What code calls it: <c>Kills</c>, for <c>SteamStats.Kills</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: Kills is SteamStats.Kills.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>What Steamworks calls it, its API Name: <c>NumWins</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("Its API Name in Steamworks: NumWins.")]
    public string ApiName { get; set; } = string.Empty;

    /// <summary>What it counts, its Type in Steamworks.</summary>
    [Tooltip("Its Type in Steamworks. Int: whole numbers. Float: decimals. Average Rate: an amount over time, such as speed.")]
    public SteamStatKind Kind { get; set; } = SteamStatKind.Int;
}

/// <summary>A DLC of the game, as Project Settings > Steam lists it.</summary>
public sealed partial class SteamDlcDefinition
{
    /// <summary>What code calls it: <c>Soundtrack</c>, for <c>SteamDlc.Soundtrack</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: Soundtrack is SteamDlc.Soundtrack.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>The DLC's own App ID in Steamworks.</summary>
    [Unique]
    [Tooltip("The DLC's own App ID in Steamworks.")]
    public uint AppId { get; set; }
}

/// <summary>The stat an achievement's steps are counted in on Steam, as Project Settings > Steam lists it.</summary>
public sealed partial class SteamProgressStat
{
    /// <summary>The achievement, one of Project Settings > Achievements with steps.</summary>
    [Unique]
    [Tooltip("The achievement, one of Achievements.")]
    public AchievementKey Achievement { get; set; }

    /// <summary>The stat its steps are counted in: an Int or a Float stat, the achievement's Progress Stat in Steamworks.</summary>
    [Tooltip("The stat its steps are counted in: the achievement's Progress Stat in Steamworks.")]
    public SteamStatKey Stat { get; set; }
}

/// <summary>What a stat counts, as Steamworks types it.</summary>
public enum SteamStatKind
{
    /// <summary>Whole numbers: kills, games won. Steamworks' INT.</summary>
    Int,

    /// <summary>Decimals: distance, the best time. Steamworks' FLOAT.</summary>
    Float,

    /// <summary>An amount over time, which Steam averages: speed, kills an hour. Steamworks' AVGRATE.</summary>
    AverageRate,
}

/// <summary>What Project Settings > Steam checks beyond its attributes: an App ID, API names Steam takes, and stats that can count steps.</summary>
internal sealed class SteamRules : SettingsRules<SteamSettings>
{
    private const string TooLong = "Steam takes an API Name of 127 bytes at most.";

    /// <inheritdoc/>
    public override void Check(SteamSettings settings, SettingsProblems problems)
    {
        if (settings.AppId == 0)
        {
            problems.Add(settings, nameof(SteamSettings.AppId), "Steamworks gives each game an App ID. 480 is Valve's Spacewar, for trying Steam out.");
        }

        foreach (SteamStatDefinition stat in settings.Stats.Where(stat => !Fits(stat.ApiName)))
        {
            problems.Add(stat, nameof(SteamStatDefinition.ApiName), TooLong);
        }

        foreach (SteamDlcDefinition dlc in settings.Dlc)
        {
            if (dlc.AppId == 0)
            {
                problems.Add(dlc, nameof(SteamDlcDefinition.AppId), "Steamworks gives each DLC an App ID of its own.");
            }
            else if (dlc.AppId == settings.AppId)
            {
                problems.Add(dlc, nameof(SteamDlcDefinition.AppId), "This is the game's own App ID. Each DLC has its own.");
            }
        }

        foreach (SteamProgressStat counted in settings.Progress)
        {
            if (settings.Of(counted.Stat) is { Kind: SteamStatKind.AverageRate })
            {
                problems.Add(counted, nameof(SteamProgressStat.Stat), "An Average Rate stat can't count an achievement's steps.");
            }
        }
    }

    /// <summary>Whether Steam takes an API name of this length: <c>k_cchStatNameMax</c>, its ending zero counted.</summary>
    private static bool Fits(string apiName) => Encoding.UTF8.GetByteCount(apiName) < SteamEvents.NameMax;
}
