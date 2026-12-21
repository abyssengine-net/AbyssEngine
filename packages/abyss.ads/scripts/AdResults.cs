namespace Abyss.Ads;

/// <summary>How an <see cref="Ads.Show"/> ended.</summary>
public enum AdOutcome
{
    /// <summary>The ad was shown and closed: an interstitial, or a rewarded ad closed before its reward was earned.</summary>
    Shown,

    /// <summary>A rewarded ad was watched far enough to earn its reward, as the network says: give it.</summary>
    Rewarded,

    /// <summary>
    /// No ad was loaded for the slot, so none was shown: the network had none to give it, one is still
    /// loading, or the player's consent isn't answered yet. <see cref="Ads.IsReady"/> says beforehand.
    /// </summary>
    NotReady,

    /// <summary>It could not be shown; <see cref="AdResult.Failure"/> says why.</summary>
    Failed,
}

/// <summary>What kind of thing kept an ad from being loaded or shown.</summary>
public enum AdError
{
    /// <summary>No ad network runs where the game does: no network's package in the game is for this platform, as on a desktop.</summary>
    NoNetwork,

    /// <summary>The network can't be reached now: no connection. Trying again later can work.</summary>
    NotConnected,

    /// <summary>The network had no ad for the slot now. Trying again later can work.</summary>
    NoFill,

    /// <summary>The slot isn't in Project Settings > Ads, or isn't of the kind asked: a banner given to <see cref="Ads.Show"/>.</summary>
    UnknownSlot,

    /// <summary>Another full-screen ad is showing.</summary>
    Busy,

    /// <summary>The network had an ad loaded and couldn't show it.</summary>
    ShowFailed,

    /// <summary>Something else; the message says what.</summary>
    Other,
}

/// <summary>Why an ad couldn't be loaded or shown.</summary>
/// <param name="Error">What kind of failure it was.</param>
/// <param name="Message">What happened, for the log rather than the player: in English, as the network said it.</param>
public sealed record AdFailure(AdError Error, string Message)
{
    /// <summary>The kind and what happened.</summary>
    public override string ToString() => $"{Error}: {Message}";
}

/// <summary>How an <see cref="Ads.Show"/> ended.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Failure">Why it couldn't be shown, where it failed.</param>
public sealed record AdResult(AdOutcome Outcome, AdFailure? Failure = null)
{
    /// <summary>Whether a rewarded ad was watched far enough to earn its reward: what to give it by.</summary>
    public bool Rewarded => Outcome == AdOutcome.Rewarded;
}

/// <summary>What asking the player for consent came to: <see cref="Ads.AskConsent"/>.</summary>
public enum AdConsent
{
    /// <summary>The law asks no consent of the player where they are, or no network runs here; ads are loaded.</summary>
    NotNeeded,

    /// <summary>
    /// The player answered the network's form, now or before: whatever they chose, ads are loaded as
    /// they chose, personalized or not.
    /// </summary>
    Answered,

    /// <summary>
    /// It couldn't be asked, such as with no connection; the log says why. Where the law needs it, no
    /// ad is loaded until it is asked again and answered.
    /// </summary>
    NotAsked,
}
