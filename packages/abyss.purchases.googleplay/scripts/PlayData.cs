namespace Abyss.Purchases.GooglePlay;

/// <summary>What Google Play answered a call: its response code (<see cref="PlayCodes"/>) and its message.</summary>
/// <param name="Code">Google Play Billing's response code.</param>
/// <param name="Message">What Google Play said of it; empty where it said nothing.</param>
internal sealed record PlayResult(int Code, string Message);

/// <summary>The products to ask Google Play for, by kind, as it takes one kind a query.</summary>
/// <param name="Inapp">The ids of one-time products: consumables and non-consumables.</param>
/// <param name="Subs">The ids of subscriptions.</param>
internal sealed record PlayQuery(List<string> Inapp, List<string> Subs);

/// <summary>The products Google Play sells, as it answered.</summary>
/// <param name="Code">Google Play Billing's response code.</param>
/// <param name="Message">What Google Play said of it.</param>
/// <param name="Products">The products it found; those it doesn't sell are left out.</param>
internal sealed record PlayProducts(int Code, string Message, List<PlayProduct>? Products);

/// <summary>A product as Google Play sells it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Type"><c>inapp</c> or <c>subs</c>.</param>
/// <param name="Name">Its name, in the player's language, without the app's.</param>
/// <param name="Description">What it is, in the player's language.</param>
/// <param name="Offers">What it is sold at: a one-time product's one price, or each of a subscription's base plans and offers.</param>
internal sealed record PlayProduct(string Id, string Type, string Name, string Description, List<PlayOffer> Offers);

/// <summary>A price a product is sold at: a subscription's at the price it renews at.</summary>
/// <param name="BasePlan">The subscription's base plan; null for a one-time product.</param>
/// <param name="Offer">The base plan's offer; null for its own price.</param>
/// <param name="Token">What buying a subscription at it is asked with; null for a one-time product.</param>
/// <param name="Price">The price as Google Play shows it: <c>$0.99</c>.</param>
/// <param name="Micros">The price in millionths of <paramref name="Currency"/>.</param>
/// <param name="Currency">The currency, by its three-letter code.</param>
internal sealed record PlayOffer(string? BasePlan, string? Offer, string? Token, string Price, long Micros, string Currency);

/// <summary>Purchases as Google Play answered: those a purchase flow ended with, or what the player has.</summary>
/// <param name="Code">Google Play Billing's response code.</param>
/// <param name="Message">What Google Play said of it.</param>
/// <param name="Purchases">The purchases.</param>
internal sealed record PlayPurchases(int Code, string Message, List<PlayPurchase>? Purchases);

/// <summary>A purchase as Google Play keeps it.</summary>
/// <param name="Products">The ids of what was bought.</param>
/// <param name="Token">What it is finished and checked by on a server.</param>
/// <param name="OrderId">Google Play's order id; null while it is pending.</param>
/// <param name="Time">When it was made, in milliseconds since 1970.</param>
/// <param name="State">1 paid for, 2 pending (<see cref="PlayCodes"/>).</param>
/// <param name="Acknowledged">Whether it was acknowledged: a non-consumable or subscription finished.</param>
/// <param name="Renewing">Whether a subscription renews.</param>
/// <param name="Account">The obfuscated account it was bought for; null where none was given.</param>
/// <param name="Json">Google Play's own record of it, which <paramref name="Signature"/> signs.</param>
/// <param name="Signature">Google Play's signature of <paramref name="Json"/>.</param>
internal sealed record PlayPurchase(List<string> Products, string Token, string? OrderId, long Time, int State, bool Acknowledged, bool Renewing, string? Account, string Json, string Signature);

/// <summary>Google Play Billing's response codes and purchase states, as its library numbers them.</summary>
internal static class PlayCodes
{
    public const int ServiceTimeout = -3;
    public const int FeatureNotSupported = -2;
    public const int ServiceDisconnected = -1;
    public const int Ok = 0;
    public const int UserCanceled = 1;
    public const int ServiceUnavailable = 2;
    public const int BillingUnavailable = 3;
    public const int ItemUnavailable = 4;
    public const int DeveloperError = 5;
    public const int Error = 6;
    public const int ItemAlreadyOwned = 7;
    public const int ItemNotOwned = 8;
    public const int NetworkError = 12;

    /// <summary>A purchase flow is under way already: the package's Java's own, as Google Play shows one at a time.</summary>
    public const int Busy = 1000;

    /// <summary>A purchase paid for.</summary>
    public const int Purchased = 1;

    /// <summary>A purchase waiting for its payment: cash at a shop, a parent's approval.</summary>
    public const int Pending = 2;
}
