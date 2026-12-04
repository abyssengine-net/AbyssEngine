namespace Abyss.Purchases.AppStore;

/// <summary>Why StoreKit couldn't do what was asked: a kind the store knows (<see cref="AppStoreKinds"/>), and StoreKit's own words.</summary>
/// <param name="Kind">What kind of failure it was.</param>
/// <param name="Message">What StoreKit said of it.</param>
internal sealed record AppStoreFailure(string Kind, string Message);

/// <summary>A product as the App Store sells it.</summary>
/// <param name="Id">Its id, set up in App Store Connect.</param>
/// <param name="Name">Its display name, in the player's language.</param>
/// <param name="Description">What it is, in the player's language.</param>
/// <param name="Price">The price as the App Store shows it: <c>$0.99</c>.</param>
/// <param name="Amount">The price as a decimal number, written invariantly: <c>0.99</c>.</param>
/// <param name="Currency">The currency, by its three-letter code.</param>
internal sealed record AppStoreListed(string Id, string Name, string Description, string Price, string Amount, string Currency);

/// <summary>The products the App Store sells, as StoreKit answered.</summary>
/// <param name="Products">Those it found; those it doesn't sell are left out.</param>
/// <param name="Failure">Why it couldn't be asked; null where it was.</param>
internal sealed record AppStoreProducts(List<AppStoreListed> Products, AppStoreFailure? Failure);

/// <summary>A verified transaction, as StoreKit keeps it.</summary>
/// <param name="Id">The transaction's id.</param>
/// <param name="ProductId">The id of what was bought.</param>
/// <param name="Time">When it was paid for, in milliseconds since 1970.</param>
/// <param name="Jws">The App Store's signed JWS of it, which a game's server checks.</param>
/// <param name="Account">The account's UUID it was bought for; null where none was given.</param>
/// <param name="Shared">Whether a family member bought it and shares it with the player.</param>
/// <param name="Expires">When a subscription runs out, in milliseconds since 1970; null for anything else.</param>
/// <param name="Renews">Whether a subscription renews as it runs out, where its status was asked.</param>
/// <param name="Revoked">Whether Apple took it back: refunded, or a family member stopped sharing it.</param>
/// <param name="Renewal">Whether it renews a subscription the player bought before, which StoreKit's side finished.</param>
internal sealed record AppStoreTransaction(string Id, string ProductId, long Time, string Jws, string? Account, bool Shared, long? Expires, bool Renews, bool Revoked, bool Renewal);

/// <summary>Transactions as StoreKit answered: those unfinished, or what the player owns.</summary>
/// <param name="Transactions">The transactions.</param>
/// <param name="Failure">Why StoreKit couldn't be asked; null where it was.</param>
internal sealed record AppStoreTransactions(List<AppStoreTransaction> Transactions, AppStoreFailure? Failure);

/// <summary>How a purchase ended, as StoreKit answered.</summary>
/// <param name="Outcome">One of <see cref="AppStoreKinds"/>' outcomes.</param>
/// <param name="Transaction">The transaction, where it was bought: paid for and not finished.</param>
/// <param name="Failure">Why it failed, where it did.</param>
internal sealed record AppStoreBuying(string Outcome, AppStoreTransaction? Transaction, AppStoreFailure? Failure);

/// <summary>Whether a transaction was finished, as StoreKit answered.</summary>
/// <param name="Failure">Why it wasn't; null where it was.</param>
internal sealed record AppStoreFinished(AppStoreFailure? Failure);

/// <summary>The words the package's Swift answers with for a purchase's outcome and a failure's kind.</summary>
internal static class AppStoreKinds
{
    public const string Bought = "bought";
    public const string Pending = "pending";
    public const string Cancelled = "cancelled";
    public const string Failed = "failed";

    public const string NotConnected = "notConnected";
    public const string NotAllowed = "notAllowed";
    public const string UnknownProduct = "unknownProduct";
    public const string Unverified = "unverified";
    public const string Other = "other";
}
