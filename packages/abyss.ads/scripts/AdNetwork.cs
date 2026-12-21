using Abyss.Core;

namespace Abyss.Ads;

/// <summary>A slot of Project Settings > Ads as a network is handed it: what code calls it, what it shows and where.</summary>
/// <param name="Key">What code calls it, which the network's own settings name its ids by.</param>
/// <param name="Kind">What it shows.</param>
/// <param name="Edge">The edge a banner is shown at.</param>
public sealed record AdNetworkSlot(AdSlotKey Key, AdKind Kind, BannerEdge Edge);

/// <summary>What a network is started with: Project Settings > Ads.</summary>
/// <param name="Slots">The slots, those with a name.</param>
/// <param name="MadeForChildren">Whether the game is made for children, which the network is to tell its ads: only ads fit for them.</param>
public sealed record AdNetworkSetup(IReadOnlyList<AdNetworkSlot> Slots, bool MadeForChildren);

/// <summary>
/// What a network tells the game of between calls. Safe from any thread: what it is told is taken to
/// the engine thread.
/// </summary>
public interface IAdNetworkEvents
{
    /// <summary>
    /// What the banner covers of the screen changed: it showed, the phone turned, or it went, as
    /// <see cref="SafeArea.None"/>. How far in from each edge it reaches, in the screen's logical
    /// pixels, the safe area beside it included: a banner at the bottom is how far up from the bottom
    /// edge its top is.
    /// </summary>
    void BannerMoved(SafeArea covered);
}

/// <summary>
/// A network that serves a game's ads: what a network's package gives <see cref="Ads.AddNetwork"/> as
/// its plugin builds. The game never calls it; <see cref="Ads"/> does, on the engine thread.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Ads"/> decides what is asked and when: a full-screen ad loaded for each slot ahead and
/// again after it was shown, a load that failed tried again later, nothing loaded before
/// <see cref="CanRequestAds"/>, and the game's sound muted while a full-screen ad shows. A network
/// reports what went wrong as an <see cref="AdFailure"/> rather than throwing; one that throws is taken
/// as <see cref="AdError.Other"/>.
/// </para>
/// <para>
/// <c>stopping</c> is cancelled as the game stops, or where what it asks is no longer wanted, as a
/// banner the game hid while it loaded: what waits on it is let go of, and nothing is shown.
/// </para>
/// </remarks>
public interface IAdNetwork
{
    /// <summary>What it is called, in the log: <c>Test Ads</c>.</summary>
    string Name { get; }

    /// <summary>Whether it serves ads where the game runs now: a phone network on its own phones only.</summary>
    bool RunsHere { get; }

    /// <summary>
    /// How long an ad it loaded can be shown for, after which it is loaded again: an hour for AdMob's.
    /// Null for as long as the game runs.
    /// </summary>
    TimeSpan? LoadedAdLifetime { get; }

    /// <summary>
    /// Whether ads may be asked of it now: the player's consent answered, now or before, or not
    /// needed where they are. Read after <see cref="Start"/>, <see cref="AskConsent"/> and
    /// <see cref="ShowPrivacyOptions"/>.
    /// </summary>
    bool CanRequestAds { get; }

    /// <summary>
    /// Whether the player must be able to change what they answered, where the law asks it, from a
    /// button of the game's: what <see cref="ShowPrivacyOptions"/> opens.
    /// </summary>
    bool PrivacyOptionsNeeded { get; }

    /// <summary>
    /// Starts the network for <paramref name="setup"/>'s slots, before anything else is asked of it;
    /// <paramref name="events"/> is told what happens between calls until <paramref name="stopping"/>.
    /// </summary>
    /// <returns>Null where it started; why not, where it didn't, after which nothing more is asked of it as the game runs.</returns>
    Task<AdFailure?> Start(AdNetworkSetup setup, IAdNetworkEvents events, CancellationToken stopping);

    /// <summary>
    /// Asks the player for consent where the law needs it, with the network's own form, shown over the
    /// game; nothing where they answered before, or it isn't needed where they are.
    /// </summary>
    /// <returns>What it came to.</returns>
    Task<AdConsent> AskConsent(CancellationToken stopping);

    /// <summary>Opens the network's form of what the player answered, for them to change it, over the game; done once it closes.</summary>
    Task ShowPrivacyOptions(CancellationToken stopping);

    /// <summary>Loads an ad for a full-screen <paramref name="slot"/>, held until it is shown.</summary>
    /// <returns>Null where one is loaded; why not, where none is.</returns>
    Task<AdFailure?> Load(AdNetworkSlot slot, CancellationToken stopping);

    /// <summary>
    /// Shows the ad loaded for <paramref name="slot"/> over the game, as soon as it is asked; done once
    /// it closes, with <see cref="AdOutcome.Rewarded"/> where a rewarded ad's reward was earned.
    /// <see cref="AdOutcome.NotReady"/> where it holds none after all, as one that ran out.
    /// </summary>
    Task<AdResult> Show(AdNetworkSlot slot, CancellationToken stopping);

    /// <summary>
    /// Loads a banner for <paramref name="slot"/> and shows it at its edge, in place of any shown,
    /// refreshing it as the network does; done once it shows. What it covers is told to
    /// <see cref="IAdNetworkEvents.BannerMoved"/>.
    /// </summary>
    /// <returns>Null where it shows; why not, where it doesn't.</returns>
    Task<AdFailure?> ShowBanner(AdNetworkSlot slot, CancellationToken stopping);

    /// <summary>Takes the banner away, and tells <see cref="IAdNetworkEvents.BannerMoved"/> it covers nothing.</summary>
    void HideBanner();
}
