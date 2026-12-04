using Abyss.Core;

namespace Abyss.Purchases.GooglePlay;

/// <summary>
/// What only Google Play needs to sell the products of Project Settings > Purchases: Project Settings >
/// Purchases > Google Play, kept in <c>settings/purchases-google-play.json</c>.
/// </summary>
[ProjectSettings("Google Play", Parent = typeof(PurchasesSettings))]
public sealed partial class GooglePlaySettings
{
    /// <summary>The base plan, and the offer, each subscription is bought with; one not listed is bought with its first base plan's own price.</summary>
    [Tooltip("The base plan, and the offer, each subscription is bought with in Google Play. One not listed is bought with its first base plan's own price.")]
    public List<GooglePlaySubscription> Subscriptions { get; set; } = [];
}

/// <summary>How a subscription is bought in Google Play: its base plan, and an offer of it or none.</summary>
public sealed partial class GooglePlaySubscription
{
    /// <summary>The subscription.</summary>
    [Unique]
    [Tooltip("The subscription, one of Products.")]
    public ProductKey Product { get; set; }

    /// <summary>The base plan's id, as Play Console has it: <c>monthly</c>.</summary>
    [Required]
    [Tooltip("The base plan's id in Play Console: monthly.")]
    public string BasePlan { get; set; } = string.Empty;

    /// <summary>An offer's id of the base plan, as Play Console has it; empty for the base plan's own price.</summary>
    [Tooltip("An offer's id of the base plan in Play Console, or empty for the base plan's own price.")]
    public string Offer { get; set; } = string.Empty;
}
