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
    public string AndroidAppId { get; set; } = AdMobIds.DemoAndroidAppId;

    /// <summary>
    /// The app ID AdMob made for the game's iOS app, on its App settings page:
    /// <c>ca-app-pub-1234567890123456~1234567890</c>. Google's demo app ID until the game has its own,
    /// for Test Ads. A build for iOS puts it in the app's <c>Info.plist</c>.
    /// </summary>
    [Tooltip("The app ID AdMob made for the game's iOS app, on its App settings page. Google's demo app ID tries Test Ads before the game has its own.")]
    public string IOSAppId { get; set; } = AdMobIds.DemoIOSAppId;

    /// <summary>
    /// Why the game asks to track the player, which iOS shows in its tracking prompt
    /// (<c>NSUserTrackingUsageDescription</c>): the prompt lets ads be picked for the player across apps.
    /// </summary>
    [Required]
    [Tooltip("Why the game asks to track the player, which iOS shows as it asks, before ads are picked for them across apps.")]
    public string TrackingReason { get; set; } = "Ads in the game can be picked for you from what you do in other apps.";

    /// <summary>The ad units AdMob made for each slot of Project Settings > Ads, which the game shows once Test Ads is off.</summary>
    [Tooltip("The ad units AdMob made for each slot of Ads, shown once Test Ads is off.")]
    public List<AdMobSlot> Slots { get; set; } = [];

    /// <summary>The app ID of the game's app on <paramref name="system"/>.</summary>
    /// <param name="system">The system the game runs on.</param>
    internal string AppIdOf(AdMobSystem system) => system == AdMobSystem.IOS ? IOSAppId : AndroidAppId;

    /// <summary>
    /// The ad unit <paramref name="slot"/> is shown from on <paramref name="system"/>: Google's demo one of its
    /// kind while <see cref="TestAds"/> is on, else the one <see cref="Slots"/> lists for it; null where none is.
    /// </summary>
    /// <param name="slot">The slot, as Project Settings > Ads has it.</param>
    /// <param name="kind">What it shows.</param>
    /// <param name="system">The system the game runs on.</param>
    internal string? AdUnitOf(AdSlotKey slot, AdKind kind, AdMobSystem system)
    {
        if (TestAds)
        {
            return AdMobIds.DemoAdUnitOf(kind, system);
        }

        AdMobSlot? listed = Slots.FirstOrDefault(listed => listed.Slot == slot);
        string unit = (system == AdMobSystem.IOS ? listed?.IOSAdUnitId : listed?.AndroidAdUnitId) ?? string.Empty;
        return unit.Length > 0 ? unit : null;
    }
}

/// <summary>The system a game shows AdMob's ads on, whose app and ad units it shows them from.</summary>
internal enum AdMobSystem
{
    /// <summary>Neither: the editor, or a computer, where AdMob shows nothing.</summary>
    None,

    /// <summary>Android's phones and tablets.</summary>
    Android,

    /// <summary>iPhones and iPads.</summary>
    IOS,
}

/// <summary>
/// A slot of Project Settings > Ads by the ad units AdMob made for it, one in each app: a game published on one
/// system alone leaves the other's empty.
/// </summary>
public sealed partial class AdMobSlot
{
    /// <summary>The slot.</summary>
    [Unique]
    [Tooltip("The slot, one of Ads' slots.")]
    public AdSlotKey Slot { get; set; }

    /// <summary>The ad unit's ID in AdMob, for the game's Android app: <c>ca-app-pub-1234567890123456/1234567890</c>; empty where it has none.</summary>
    [Unique]
    [Tooltip("The ID of the ad unit AdMob made for the slot in the game's Android app: ca-app-pub-1234567890123456/1234567890. Empty where the game isn't published for Android.")]
    public string AndroidAdUnitId { get; set; } = string.Empty;

    /// <summary>The ad unit's ID in AdMob, for the game's iOS app: <c>ca-app-pub-1234567890123456/1234567890</c>; empty where it has none.</summary>
    [Unique]
    [Tooltip("The ID of the ad unit AdMob made for the slot in the game's iOS app: ca-app-pub-1234567890123456/1234567890. Empty where the game isn't published for iOS.")]
    public string IOSAdUnitId { get; set; } = string.Empty;
}

/// <summary>
/// Google's demo IDs, which show test ads with no AdMob account: the app's, and an ad unit of each kind, on
/// each system, as Google's test ads pages list them: the Next-Gen SDK's for Android, the iOS SDK's.
/// </summary>
internal static class AdMobIds
{
    /// <summary>What every AdMob ID starts with.</summary>
    private const string Start = "ca-app-pub-";

    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789");

    /// <summary>Google's demo app ID on Android.</summary>
    public const string DemoAndroidAppId = "ca-app-pub-3940256099942544~3347511713";

    /// <summary>Google's demo anchored adaptive banner on Android.</summary>
    public const string DemoAndroidBanner = "ca-app-pub-3940256099942544/9214589741";

    /// <summary>Google's demo interstitial on Android.</summary>
    public const string DemoAndroidInterstitial = "ca-app-pub-3940256099942544/1033173712";

    /// <summary>Google's demo rewarded ad on Android.</summary>
    public const string DemoAndroidRewarded = "ca-app-pub-3940256099942544/5224354917";

    /// <summary>Google's demo app ID on iOS.</summary>
    public const string DemoIOSAppId = "ca-app-pub-3940256099942544~1458002511";

    /// <summary>Google's demo anchored adaptive banner on iOS.</summary>
    public const string DemoIOSBanner = "ca-app-pub-3940256099942544/2435281174";

    /// <summary>Google's demo interstitial on iOS.</summary>
    public const string DemoIOSInterstitial = "ca-app-pub-3940256099942544/4411468910";

    /// <summary>Google's demo rewarded ad on iOS.</summary>
    public const string DemoIOSRewarded = "ca-app-pub-3940256099942544/1712485313";

    /// <summary>The publisher part of every demo ID, which no game's own has.</summary>
    public const string DemoPublisher = "ca-app-pub-3940256099942544";

    /// <summary>Google's demo ad unit of <paramref name="kind"/> on <paramref name="system"/>.</summary>
    /// <param name="kind">What it shows.</param>
    /// <param name="system">The system the game runs on.</param>
    public static string DemoAdUnitOf(AdKind kind, AdMobSystem system) => (kind, system == AdMobSystem.IOS) switch
    {
        (AdKind.Banner, true) => DemoIOSBanner,
        (AdKind.Rewarded, true) => DemoIOSRewarded,
        (_, true) => DemoIOSInterstitial,
        (AdKind.Banner, false) => DemoAndroidBanner,
        (AdKind.Rewarded, false) => DemoAndroidRewarded,
        _ => DemoAndroidInterstitial,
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
/// <remarks>
/// Every ID is checked for both systems alike, and each may be empty, as a game may be published on one
/// alone: a slot with no ad unit for its system shows no ad there, and the log says so, and a build for a
/// system whose app ID is empty stops, saying it isn't set.
/// </remarks>
internal sealed class AdMobRules : SettingsRules<AdMobSettings>
{
    /// <inheritdoc/>
    public override void Check(AdMobSettings settings, SettingsProblems problems)
    {
        AppId(settings, nameof(AdMobSettings.AndroidAppId), settings.AndroidAppId, "Android", problems);
        AppId(settings, nameof(AdMobSettings.IOSAppId), settings.IOSAppId, "iOS", problems);
        foreach (AdMobSlot slot in settings.Slots)
        {
            AdUnit(settings.TestAds, slot, nameof(AdMobSlot.AndroidAdUnitId), slot.AndroidAdUnitId, problems);
            AdUnit(settings.TestAds, slot, nameof(AdMobSlot.IOSAdUnitId), slot.IOSAdUnitId, problems);
        }
    }

    private static void AppId(AdMobSettings settings, string member, string id, string system, SettingsProblems problems)
    {
        if (id.Length == 0)
        {
            return;
        }

        if (!AdMobIds.IsAppId(id))
        {
            problems.Add(settings, member, "An app ID is ca-app-pub-, digits, a ~ and digits, such as ca-app-pub-1234567890123456~1234567890.");
        }
        else if (!settings.TestAds && AdMobIds.IsDemo(id))
        {
            problems.Add(settings, member, $"Google's demo app ID shows only test ads. Give the app ID AdMob made for the game's {system} app, leave it empty where the game isn't published for {system}, or turn Test Ads on.");
        }
    }

    private static void AdUnit(bool testAds, AdMobSlot slot, string member, string id, SettingsProblems problems)
    {
        if (id.Length == 0)
        {
            return;
        }

        if (!AdMobIds.IsAdUnitId(id))
        {
            problems.Add(slot, member, "An ad unit ID is ca-app-pub-, digits, a / and digits, such as ca-app-pub-1234567890123456/1234567890.");
        }
        else if (!testAds && AdMobIds.IsDemo(id))
        {
            problems.Add(slot, member, "Google's demo ad units show only test ads. Give the ad unit AdMob made for the slot, or turn Test Ads on.");
        }
    }
}
