using Abyss.Core;

namespace Abyss.Ads.AdMob;

/// <summary>
/// The package's Swift, <c>ios/swift/AdMobKit.swift</c>, which reaches Google's Mobile Ads SDK and the User
/// Messaging Platform on iOS: each call answered with JSON, read as the records of <c>AdMobNetwork.cs</c>, as the
/// package's Java answers on Android.
/// </summary>
internal static partial class AdMobKit
{
    /// <summary>The network what the banner covers goes to: the one the game plays with.</summary>
    internal static AdMobNetwork? Network { get; set; }

    [SwiftImport]
    internal static partial Task<AdMobAnswer> Start(string app, bool children);

    [SwiftImport]
    internal static partial Task<AdMobAnswer> Consent();

    [SwiftImport]
    internal static partial Task<AdMobAnswer> PrivacyOptions();

    [SwiftImport]
    internal static partial Task<AdMobAnswer> Load(string slot, bool rewarded, string unit);

    [SwiftImport]
    internal static partial Task<AdMobShown> Show(string slot);

    [SwiftImport]
    internal static partial Task<AdMobAnswer> ShowBanner(string unit, bool top, int ask);

    [SwiftImport]
    internal static partial void HideBanner(int ask);

    /// <summary>What the banner covers, in points, which Swift tells from the main thread; run at the next frame.</summary>
    [SwiftExport]
    internal static void BannerMoved(float top, float right, float bottom, float left) =>
        Network?.Moved(new SafeArea(top, right, bottom, left));
}

/// <summary>
/// AdMob through the package's Swift. Each ask to show or hide the banner is numbered in the order the game
/// makes it, as each reaches the main thread through a task of its own, in whatever order: an older one that
/// arrives late does nothing there, so a banner hidden while it loads stays hidden.
/// </summary>
internal sealed class AdMobInSwift : IAdMobPlatform
{
    private int _asks;

    /// <inheritdoc/>
    public Task<AdMobAnswer> Start(string app, bool children) => AdMobKit.Start(app, children);

    /// <inheritdoc/>
    public Task<AdMobAnswer> Consent() => AdMobKit.Consent();

    /// <inheritdoc/>
    public Task<AdMobAnswer> PrivacyOptions() => AdMobKit.PrivacyOptions();

    /// <inheritdoc/>
    public Task<AdMobAnswer> Load(string slot, bool rewarded, string unit) => AdMobKit.Load(slot, rewarded, unit);

    /// <inheritdoc/>
    public Task<AdMobShown> Show(string slot) => AdMobKit.Show(slot);

    /// <inheritdoc/>
    public Task<AdMobAnswer> ShowBanner(string unit, bool top) => AdMobKit.ShowBanner(unit, top, Interlocked.Increment(ref _asks));

    /// <inheritdoc/>
    public void HideBanner() => AdMobKit.HideBanner(Interlocked.Increment(ref _asks));
}
