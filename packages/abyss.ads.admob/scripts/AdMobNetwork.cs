using Abyss.Core;

namespace Abyss.Ads.AdMob;

/// <summary>
/// What the network asks of AdMob: the package's Java on Android (<c>AdMobAds</c>), its Swift on iOS
/// (<c>AdMobKit</c>), a stand-in in its tests. Both answer alike.
/// </summary>
internal interface IAdMobPlatform
{
    /// <summary>Keeps the app's ID and whether the game is made for children for what is asked next; answers the consent kept from the last run.</summary>
    Task<AdMobAnswer> Start(string app, bool children);

    /// <summary>Asks the player for consent with the User Messaging Platform's form, where the law needs it and they haven't answered.</summary>
    Task<AdMobAnswer> Consent();

    /// <summary>Opens the User Messaging Platform's form of what the player answered; answers once it closes.</summary>
    Task<AdMobAnswer> PrivacyOptions();

    /// <summary>Loads a full-screen ad from an ad unit, held for a slot until it is shown.</summary>
    Task<AdMobAnswer> Load(string slot, bool rewarded, string unit);

    /// <summary>Shows the ad held for a slot over the game; answers once it closes.</summary>
    Task<AdMobShown> Show(string slot);

    /// <summary>Loads a banner from an ad unit and shows it at the top of the game or the bottom; answers once it shows.</summary>
    Task<AdMobAnswer> ShowBanner(string unit, bool top);

    /// <summary>Takes the banner away.</summary>
    void HideBanner();
}

/// <summary>What AdMob answered a call, and the player's consent as the User Messaging Platform has it then.</summary>
/// <param name="Error">
/// What went wrong, by the Android SDK's own name for it, such as <c>NO_FILL</c>, a consent form's error's,
/// such as <c>INTERNET_ERROR</c>, or the package's own <c>NOT_STARTED</c>; empty where nothing did. The
/// package's Swift names an iOS error that means the same by Android's name.
/// </param>
/// <param name="Message">What AdMob said of it; empty where it said nothing.</param>
/// <param name="CanRequestAds">Whether ads may be asked for now, as the player's consent stands.</param>
/// <param name="PrivacyOptions">Whether the player must be able to open the privacy options form.</param>
/// <param name="Consent">The platform's consent status: 0 unknown, 1 not required, 2 required, 3 obtained (<see cref="AdMobConsent"/>).</param>
internal sealed record AdMobAnswer(string Error, string Message, bool CanRequestAds, bool PrivacyOptions, int Consent);

/// <summary>How showing a full-screen ad ended.</summary>
/// <param name="Outcome"><c>shown</c>, <c>rewarded</c>, <c>notReady</c> where none was held, or <c>failed</c>.</param>
/// <param name="Error">Why it failed, by the SDK's own name for it, as <see cref="AdMobAnswer.Error"/>; empty where it didn't.</param>
/// <param name="Message">What AdMob said of it.</param>
internal sealed record AdMobShown(string Outcome, string Error, string Message);

/// <summary>The User Messaging Platform's consent statuses, as <c>ConsentInformation.ConsentStatus</c> numbers them.</summary>
internal static class AdMobConsent
{
    public const int NotRequired = 1;
    public const int Obtained = 3;
}

/// <summary>
/// Google AdMob as the network of Ads: the slots of Project Settings > Ads shown from the ad units
/// Project Settings > Ads > AdMob gives them, on Android and iOS, and the player's consent asked with
/// Google's User Messaging Platform.
/// </summary>
/// <remarks>
/// <para>
/// The SDK is started by the first ad asked for, which Ads asks only once <see cref="CanRequestAds"/>:
/// Google asks that nothing of it starts before the player's consent where the law needs it. Each
/// answer of the package's Java or Swift carries the consent as it stands then.
/// </para>
/// <para>
/// With <see cref="AdMobSettings.TestAds"/> on, every slot shows Google's demo ad unit of its kind, and
/// a built game says so in its log as the network starts.
/// </para>
/// </remarks>
/// <param name="platform">The package's Java or Swift.</param>
/// <param name="settings">Project Settings > Ads > AdMob, read as the network starts.</param>
/// <param name="system">The system the game runs on, whose app and ad units are shown; none where AdMob doesn't run.</param>
internal sealed class AdMobNetwork(IAdMobPlatform platform, Func<AdMobSettings> settings, AdMobSystem system) : IAdNetwork
{
    private const string Source = "ads";

    private AdMobSettings _settings = new();
    private IAdNetworkEvents? _events;

    /// <inheritdoc/>
    public string Name => "AdMob";

    /// <inheritdoc/>
    public bool RunsHere { get; } = system != AdMobSystem.None;

    /// <inheritdoc/>
    /// <remarks>An hour, after which Google may not show an interstitial or rewarded ad loaded before.</remarks>
    public TimeSpan? LoadedAdLifetime => TimeSpan.FromHours(1);

    /// <inheritdoc/>
    public bool CanRequestAds { get; private set; }

    /// <inheritdoc/>
    public bool PrivacyOptionsNeeded { get; private set; }

    /// <inheritdoc/>
    public async Task<AdFailure?> Start(AdNetworkSetup setup, IAdNetworkEvents events, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _settings = settings();
        _events = events;
        if (_settings.TestAds)
        {
            Log.Write(LogSeverity.Warning, Source, "Test Ads is on in Project Settings > Ads > AdMob, so the game shows Google's test ads, which earn nothing: turn it off before the game is published.");
        }

        return Failure(Took(await platform.Start(_settings.AppIdOf(system), setup.MadeForChildren).WaitAsync(stopping)));
    }

    /// <inheritdoc/>
    public async Task<AdConsent> AskConsent(CancellationToken stopping)
    {
        AdMobAnswer answer = Took(await platform.Consent().WaitAsync(stopping));
        if (Failure(answer) is { } failure)
        {
            Log.Write(LogSeverity.Warning, Source, $"AdMob could not ask for the player's consent, so where the law needs it no ad is loaded until it is asked again: {failure.Message}");
            return AdConsent.NotAsked;
        }

        return answer.Consent switch
        {
            AdMobConsent.NotRequired => AdConsent.NotNeeded,
            AdMobConsent.Obtained => AdConsent.Answered,
            _ => AdConsent.NotAsked,
        };
    }

    /// <inheritdoc/>
    public async Task ShowPrivacyOptions(CancellationToken stopping)
    {
        AdMobAnswer answer = Took(await platform.PrivacyOptions().WaitAsync(stopping));
        if (Failure(answer) is { } failure)
        {
            Log.Write(LogSeverity.Warning, Source, $"AdMob could not show the privacy options: {failure.Message}");
        }
    }

    /// <inheritdoc/>
    public async Task<AdFailure?> Load(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (_settings.AdUnitOf(slot.Key, slot.Kind, system) is not { } unit)
        {
            return NoAdUnit(slot);
        }

        return Failure(Took(await platform.Load(slot.Key.Name, slot.Kind == AdKind.Rewarded, unit).WaitAsync(stopping)));
    }

    /// <inheritdoc/>
    public async Task<AdResult> Show(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        AdMobShown shown = await platform.Show(slot.Key.Name).WaitAsync(stopping);
        return shown.Outcome switch
        {
            "rewarded" => new AdResult(AdOutcome.Rewarded),
            "shown" => new AdResult(AdOutcome.Shown),
            "notReady" => new AdResult(AdOutcome.NotReady),
            _ => new AdResult(AdOutcome.Failed, new AdFailure(AdError.ShowFailed, Said(shown.Error, shown.Message))),
        };
    }

    /// <inheritdoc/>
    public async Task<AdFailure?> ShowBanner(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (_settings.AdUnitOf(slot.Key, slot.Kind, system) is not { } unit)
        {
            return NoAdUnit(slot);
        }

        return Failure(Took(await platform.ShowBanner(unit, slot.Edge == BannerEdge.Top).WaitAsync(stopping)));
    }

    /// <inheritdoc/>
    public void HideBanner() => platform.HideBanner();

    /// <summary>What the banner covers, as the package's Java or Swift told it.</summary>
    internal void Moved(SafeArea covered) => _events?.BannerMoved(covered);

    /// <summary>
    /// Why <paramref name="answer"/> says nothing was done, by the kind Ads tells the game: no ad to give
    /// and no connection are each their own, as trying again later can work.
    /// </summary>
    internal static AdFailure? Failure(AdMobAnswer answer) => answer.Error switch
    {
        null or "" => null,
        "NO_FILL" => new AdFailure(AdError.NoFill, Said(answer.Error, answer.Message)),
        "NETWORK_ERROR" or "TIMEOUT" or "INTERNET_ERROR" or "TIME_OUT" => new AdFailure(AdError.NotConnected, Said(answer.Error, answer.Message)),
        _ => new AdFailure(AdError.Other, Said(answer.Error, answer.Message)),
    };

    private static string Said(string error, string message) =>
        string.IsNullOrEmpty(message) ? error : $"{message} ({error})";

    private AdFailure NoAdUnit(AdNetworkSlot slot) =>
        new(AdError.UnknownSlot, system == AdMobSystem.IOS
            ? $"{slot.Key} has no iOS Ad Unit ID in Project Settings > Ads > AdMob"
            : $"{slot.Key} has no Android Ad Unit ID in Project Settings > Ads > AdMob");

    /// <summary>The player's consent as <paramref name="answer"/> carries it, kept for Ads to read.</summary>
    private AdMobAnswer Took(AdMobAnswer answer)
    {
        CanRequestAds = answer.CanRequestAds;
        PrivacyOptionsNeeded = answer.PrivacyOptions;
        return answer;
    }
}
