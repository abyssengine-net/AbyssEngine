using Abyss.Ads;
using Abyss.Ads.AdMob;
using Abyss.Core;

// Built after Ads' plugin, which the package needs, so the service is there to add the network to.
[assembly: AbyssPlugin<AdMobPlugin>]

namespace Abyss.Ads.AdMob;

/// <summary>
/// AdMob as a network of Ads: added as the game's plugins build, and picked where the game runs on
/// Android or iOS, through the package's Java or its Swift. In the editor Test Ads answers.
/// </summary>
public sealed class AdMobPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        AdMobSystem system = OperatingSystem.IsAndroid() ? AdMobSystem.Android
            : OperatingSystem.IsIOS() ? AdMobSystem.IOS
            : AdMobSystem.None;
        IAdMobPlatform platform = system == AdMobSystem.IOS ? new AdMobInSwift() : new AdMobInJava();
        var network = new AdMobNetwork(platform, () => world.Settings<AdMobSettings>(), system);
        AdMobAds.Network = network;
        AdMobKit.Network = network;
        world.Services.Get<Ads>().AddNetwork(network);
    }
}

/// <summary>
/// The package's Java, <c>android/java/abyss/ads/admob/AdMobAds.java</c>, which reaches the GMA Next-Gen
/// SDK and the User Messaging Platform: each call answered with JSON, read as the records of
/// <c>AdMobNetwork.cs</c>.
/// </summary>
internal static partial class AdMobAds
{
    /// <summary>The network what the banner covers goes to: the one the game plays with.</summary>
    internal static AdMobNetwork? Network { get; set; }

    [JavaImport]
    internal static partial Task<AdMobAnswer> Start(string app, bool children);

    [JavaImport]
    internal static partial Task<AdMobAnswer> Consent();

    [JavaImport]
    internal static partial Task<AdMobAnswer> PrivacyOptions();

    [JavaImport]
    internal static partial Task<AdMobAnswer> Load(string slot, bool rewarded, string unit);

    [JavaImport]
    internal static partial Task<AdMobShown> Show(string slot);

    [JavaImport]
    internal static partial Task<AdMobAnswer> ShowBanner(string unit, bool top);

    [JavaImport]
    internal static partial void HideBanner();

    /// <summary>What the banner covers, which Java tells from the UI thread; run at the next frame.</summary>
    [JavaExport]
    internal static void BannerMoved(float top, float right, float bottom, float left) =>
        Network?.Moved(new SafeArea(top, right, bottom, left));
}

/// <summary>AdMob through the package's Java.</summary>
internal sealed class AdMobInJava : IAdMobPlatform
{
    /// <inheritdoc/>
    public Task<AdMobAnswer> Start(string app, bool children) => AdMobAds.Start(app, children);

    /// <inheritdoc/>
    public Task<AdMobAnswer> Consent() => AdMobAds.Consent();

    /// <inheritdoc/>
    public Task<AdMobAnswer> PrivacyOptions() => AdMobAds.PrivacyOptions();

    /// <inheritdoc/>
    public Task<AdMobAnswer> Load(string slot, bool rewarded, string unit) => AdMobAds.Load(slot, rewarded, unit);

    /// <inheritdoc/>
    public Task<AdMobShown> Show(string slot) => AdMobAds.Show(slot);

    /// <inheritdoc/>
    public Task<AdMobAnswer> ShowBanner(string unit, bool top) => AdMobAds.ShowBanner(unit, top);

    /// <inheritdoc/>
    public void HideBanner() => AdMobAds.HideBanner();
}
