using Abyss.Core;

namespace Abyss.Ads;

/// <summary>What an ad slot shows.</summary>
public enum AdKind
{
    /// <summary>A strip at the top or the bottom of the screen, over the game while the game shows it, which the network refreshes by itself.</summary>
    Banner,

    /// <summary>A full-screen ad between two parts of the game, such as two levels, which the player closes.</summary>
    Interstitial,

    /// <summary>A full-screen ad the player chooses to watch for a reward, such as an extra life: the reward is the game's to give once it was watched.</summary>
    Rewarded,
}

/// <summary>The edge of the screen a banner is shown at, inside the safe area.</summary>
public enum BannerEdge
{
    /// <summary>The bottom, above a phone's home bar.</summary>
    Bottom,

    /// <summary>The top, below a phone's notch or camera.</summary>
    Top,
}

/// <summary>
/// A slot of Project Settings > Ads as code names it: <c>AdSlots.ExtraLife</c>, one of the keys the
/// game's build makes of the list, named by each slot's <see cref="AdSlotDefinition.Name"/>.
/// </summary>
/// <param name="Name">Its name, as the list has it.</param>
public readonly record struct AdSlotKey(string Name)
{
    /// <summary>Its name.</summary>
    public override string ToString() => Name ?? string.Empty;
}

/// <summary>
/// Where the game shows ads, Project Settings > Ads: each place a slot, named for code and of a kind,
/// and how the player's consent is asked. Kept in <c>settings/ads.json</c>, which a built game
/// carries.
/// </summary>
/// <remarks>
/// Nothing here belongs to one network. A network's own package keeps what only it needs on a page of
/// its own, such as the id each slot has in its console.
/// </remarks>
[ProjectSettings("Ads")]
public sealed partial class AdsSettings
{
    /// <summary>The slots, each a key of <c>AdSlots</c> in the game's code.</summary>
    [Keys("AdSlots", typeof(AdSlotKey))]
    [Tooltip("The places the game shows ads: each a key of AdSlots in your code, of a kind.")]
    public List<AdSlotDefinition> Slots { get; set; } = [];

    /// <summary>
    /// Whether the player is asked for consent as the game starts, where the law needs it: what
    /// <see cref="Ads.AskConsent"/> does. Off, the game asks it itself, and nothing is loaded before
    /// where consent is needed.
    /// </summary>
    [Tooltip("Ask the player for consent as the game starts, where the law needs it. Off: call AskConsent yourself; no ad loads before it where consent is needed.")]
    public bool AskConsentAtStart { get; set; } = true;

    /// <summary>
    /// Whether the game is made for children: every network is told so, and shows only ads fit for
    /// them, as Google Play's Families policy and the US's COPPA ask of a game for children.
    /// </summary>
    [Tooltip("The game is made for children: networks are told so, and show only ads fit for them.")]
    public bool MadeForChildren { get; set; }

    /// <summary>The slot named <paramref name="slot"/>, or null where none is.</summary>
    public AdSlotDefinition? Of(AdSlotKey slot) =>
        Slots.FirstOrDefault(defined => string.Equals(defined.Name, slot.Name, StringComparison.Ordinal));
}

/// <summary>A place the game shows ads, as Project Settings > Ads lists it.</summary>
public sealed partial class AdSlotDefinition
{
    /// <summary>What code calls it: <c>ExtraLife</c>, for <c>AdSlots.ExtraLife</c>.</summary>
    [KeyName]
    [Tooltip("What your code calls it: ExtraLife is AdSlots.ExtraLife.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>What it shows.</summary>
    [Tooltip("Banner: a strip over the game. Interstitial: full screen, between levels. Rewarded: full screen, watched for a reward.")]
    public AdKind Kind { get; set; } = AdKind.Interstitial;

    /// <summary>The edge a banner is shown at; a full-screen ad takes the whole screen.</summary>
    [Tooltip("Where a banner shows: at the bottom of the screen or the top. A full-screen ad takes the whole screen.")]
    public BannerEdge Edge { get; set; } = BannerEdge.Bottom;
}
