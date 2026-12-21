using System.Buffers;
using Abyss.Core;

namespace Abyss.Ads.AdMob;

/// <summary>
/// What only AdMob needs to show the slots of Project Settings > Ads: Project Settings > Ads > AdMob,
/// kept in <c>settings/ads-admob.json</c>, which a built game carries.
/// </summary>
/// <remarks>
/// With <see cref="TestAds"/> on, as it starts, the game shows Google's test ads through Google's demo
/// ad units, whatever <see cref="Slots"/> lists: they earn nothing and are safe to click, where clicking
/// the game's own ads can get an AdMob account closed.
/// </remarks>
[ProjectSettings("AdMob", Parent = typeof(AdsSettings))]
public sealed partial class AdMobSettings
{
    /// <summary>
    /// Whether the game shows Google's test ads, through Google's demo ad units, in place of its own: on
    /// until the game is published. A built game says so in its log while it is on.
    /// </summary>
    [Tooltip("Show Google's test ads, which earn nothing and are safe to click. Turn it off to publish: a built game says so in its log while it is on.")]
    public bool TestAds { get; set; } = true;

    /// <summary>
    /// The app ID AdMob made for the game's Android app, on its App settings page:
    /// <c>ca-app-pub-1234567890123456~1234567890</c>. Google's demo app ID until the game has its own,
    /// for Test Ads. A build for Android puts it in the app's manifest.
    /// </summary>
    [Tooltip("The app ID AdMob made for the game's Android app, on its App settings page. Google's demo app ID tries Test Ads before the game has its own.")]
    public string AndroidAppId { get; set; } = AdMobIds.DemoAppId;

    /// <summary>The ad unit AdMob made for each slot of Project Settings > Ads, which the game shows once Test Ads is off.</summary>
    [Tooltip("The ad unit AdMob made for each slot of Ads, shown once Test Ads is off.")]
    public List<AdMobSlot> Slots { get; set; } = [];

    /// <summary>
    /// The ad unit <paramref name="slot"/> is shown from on Android: Google's demo one of its kind while
    /// <see cref="TestAds"/> is on, else the one <see cref="Slots"/> lists for it; null where none is.
    /// </summary>
    /// <param name="slot">The slot, as Project Settings > Ads has it.</param>
    /// <param name="kind">What it shows.</param>
    internal string? AndroidAdUnitOf(AdSlotKey slot, AdKind kind) =>
        TestAds
            ? AdMobIds.DemoAdUnitOf(kind)
            : Slots.FirstOrDefault(listed => listed.Slot == slot) is { AndroidAdUnitId.Length: > 0 } listed ? listed.AndroidAdUnitId : null;
}

/// <summary>A slot of Project Settings > Ads by the ad unit AdMob made for it.</summary>
public sealed partial class AdMobSlot
{
    /// <summary>The slot.</summary>
    [Unique]
    [Tooltip("The slot, one of Ads' slots.")]
    public AdSlotKey Slot { get; set; }

    /// <summary>The ad unit's ID in AdMob, for the game's Android app: <c>ca-app-pub-1234567890123456/1234567890</c>.</summary>
    [Required]
    [Unique]
    [Tooltip("The ID of the ad unit AdMob made for the slot in the game's Android app: ca-app-pub-1234567890123456/1234567890.")]
    public string AndroidAdUnitId { get; set; } = string.Empty;
}

/// <summary>
/// Google's demo IDs, which show test ads with no AdMob account: the app's, and an ad unit of each kind,
/// as Google's Next-Gen SDK's test ads page lists them.
/// </summary>
internal static class AdMobIds
{
    /// <summary>What every AdMob ID starts with.</summary>
    private const string Start = "ca-app-pub-";

    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789");

    /// <summary>Google's demo app ID.</summary>
    public const string DemoAppId = "ca-app-pub-3940256099942544~3347511713";

    /// <summary>Google's demo anchored adaptive banner.</summary>
    public const string DemoBanner = "ca-app-pub-3940256099942544/9214589741";

    /// <summary>Google's demo interstitial.</summary>
    public const string DemoInterstitial = "ca-app-pub-3940256099942544/1033173712";

    /// <summary>Google's demo rewarded ad.</summary>
    public const string DemoRewarded = "ca-app-pub-3940256099942544/5224354917";

    /// <summary>The publisher part of every demo ID, which no game's own has.</summary>
    public const string DemoPublisher = "ca-app-pub-3940256099942544";

    /// <summary>Google's demo ad unit of <paramref name="kind"/>.</summary>
    /// <param name="kind">What it shows.</param>
    public static string DemoAdUnitOf(AdKind kind) => kind switch
    {
        AdKind.Banner => DemoBanner,
        AdKind.Rewarded => DemoRewarded,
        _ => DemoInterstitial,
    };

    /// <summary>Whether <paramref name="id"/>, an app's or an ad unit's, is one of Google's demo IDs.</summary>
    /// <param name="id">The ID.</param>
    public static bool IsDemo(string id) =>
        id.StartsWith(DemoPublisher, StringComparison.Ordinal) && id.Length > DemoPublisher.Length && id[DemoPublisher.Length] is '~' or '/';

    /// <summary>Whether <paramref name="id"/> is written as an app ID: <c>ca-app-pub-</c>, digits, <c>~</c> and digits.</summary>
    public static bool IsAppId(string id) => IsId(id, '~');

    /// <summary>Whether <paramref name="id"/> is written as an ad unit ID: <c>ca-app-pub-</c>, digits, <c>/</c> and digits.</summary>
    public static bool IsAdUnitId(string id) => IsId(id, '/');

    /// <summary>Whether <paramref name="id"/> is <c>ca-app-pub-</c>, digits, <paramref name="between"/> and digits.</summary>
    private static bool IsId(string id, char between)
    {
        int at = id.IndexOf(between, StringComparison.Ordinal);
        return id.StartsWith(Start, StringComparison.Ordinal)
            && at > Start.Length
            && at < id.Length - 1
            && !id.AsSpan(Start.Length, at - Start.Length).ContainsAnyExcept(Digits)
            && !id.AsSpan(at + 1).ContainsAnyExcept(Digits);
    }
}

/// <summary>
/// Checks Project Settings > Ads > AdMob: IDs written as AdMob writes them, and none of Google's demo
/// ones once Test Ads is off, as a published game showing test ads earns nothing.
/// </summary>
internal sealed class AdMobRules : SettingsRules<AdMobSettings>
{
    /// <inheritdoc/>
    public override void Check(AdMobSettings settings, SettingsProblems problems)
    {
        if (settings.AndroidAppId.Length == 0)
        {
            problems.Add(settings, nameof(AdMobSettings.AndroidAppId), $"AdMob gives each app an app ID, which a build for Android needs. Google's demo app ID, {AdMobIds.DemoAppId}, tries Test Ads.");
        }
        else if (!AdMobIds.IsAppId(settings.AndroidAppId))
        {
            problems.Add(settings, nameof(AdMobSettings.AndroidAppId), "An app ID is ca-app-pub-, digits, a ~ and digits, such as ca-app-pub-1234567890123456~1234567890.");
        }
        else if (!settings.TestAds && AdMobIds.IsDemo(settings.AndroidAppId))
        {
            problems.Add(settings, nameof(AdMobSettings.AndroidAppId), "Google's demo app ID shows only test ads. Give the app ID AdMob made for the game, or turn Test Ads on.");
        }

        foreach (AdMobSlot slot in settings.Slots.Where(slot => slot.AndroidAdUnitId.Length > 0))
        {
            if (!AdMobIds.IsAdUnitId(slot.AndroidAdUnitId))
            {
                problems.Add(slot, nameof(AdMobSlot.AndroidAdUnitId), "An ad unit ID is ca-app-pub-, digits, a / and digits, such as ca-app-pub-1234567890123456/1234567890.");
            }
            else if (!settings.TestAds && AdMobIds.IsDemo(slot.AndroidAdUnitId))
            {
                problems.Add(slot, nameof(AdMobSlot.AndroidAdUnitId), "Google's demo ad units show only test ads. Give the ad unit AdMob made for the slot, or turn Test Ads on.");
            }
        }
    }
}
