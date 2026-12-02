namespace Abyss.Purchases;

/// <summary>How a <see cref="Purchases.Buy"/> ended.</summary>
public enum BuyOutcome
{
    /// <summary>Paid for, and handed to <see cref="Purchases.OnBought(Action{Purchase})"/> before <c>Buy</c> returned; <see cref="BuyResult.Granted"/> says whether it was granted.</summary>
    Bought,

    /// <summary>
    /// Waiting for payment or for someone's approval: a parent asked to approve it, or a payment made
    /// later in cash. Nothing is granted yet; once it is paid, it comes to
    /// <see cref="Purchases.OnBought(Action{Purchase})"/>, perhaps after the game is next started.
    /// </summary>
    Deferred,

    /// <summary>The player changed their mind; nothing was bought.</summary>
    Cancelled,

    /// <summary>It could not be bought; <see cref="BuyResult.Failure"/> says why.</summary>
    Failed,
}

/// <summary>What kind of thing kept the store from doing what was asked.</summary>
public enum PurchaseError
{
    /// <summary>Nothing sells where the game runs: no store's package in the game is for this platform.</summary>
    NoStore,

    /// <summary>The store can't be reached now: no network, or the store's app is busy. Trying again later can work.</summary>
    NotConnected,

    /// <summary>Purchases are turned off here: by parental controls, or with no account signed in to the store.</summary>
    NotAllowed,

    /// <summary>The store doesn't sell the product: it isn't set up there, or isn't in Project Settings > Purchases.</summary>
    UnknownProduct,

    /// <summary>The player has it already: a non-consumable they bought, a subscription that runs, or a consumable whose last purchase isn't granted yet.</summary>
    AlreadyOwned,

    /// <summary>The same product is being bought already, or waits for payment.</summary>
    Busy,

    /// <summary>The store didn't take the payment.</summary>
    PaymentDeclined,

    /// <summary>The player cancelled what the store asked of them, such as signing in to restore.</summary>
    Cancelled,

    /// <summary>The store's proof of a purchase didn't check out.</summary>
    Unverified,

    /// <summary>Something else; the message says what.</summary>
    Other,
}

/// <summary>Why the store could not do what was asked.</summary>
/// <param name="Error">What kind of failure it was.</param>
/// <param name="Message">What happened, for the log rather than the player: in English, as the store said it.</param>
public sealed record PurchaseFailure(PurchaseError Error, string Message)
{
    /// <summary>
    /// Whether asking again later can work, as the store says: by default where it couldn't be
    /// reached, or the product was being bought.
    /// </summary>
    public bool CanRetry { get; init; } = Error is PurchaseError.NotConnected or PurchaseError.Busy;

    /// <summary>The kind and what happened.</summary>
    public override string ToString() => $"{Error}: {Message}";
}

/// <summary>
/// A purchase the store says is paid for, as <see cref="Purchases.OnBought(Action{Purchase})"/> is
/// handed it to grant.
/// </summary>
public sealed record Purchase
{
    /// <summary>What was bought, as code names it: compare it with <c>Products.Gems100</c>.</summary>
    public required ProductKey Product { get; init; }

    /// <summary>What the store knows it by: its id in Project Settings > Purchases.</summary>
    public required string ProductId { get; init; }

    /// <summary>What buying it gives.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>
    /// The rewards it gives, and how much of each, as Project Settings > Purchases says as it is
    /// granted: grant them all, and save once, so the purchase is granted whole or not at all.
    /// </summary>
    public IReadOnlyList<RewardAmount> Gives { get; init; } = [];

    /// <summary>
    /// The store's own id of this purchase, never the same for two: what a game that keeps purchases
    /// on its own server tells a repeat by.
    /// </summary>
    public required string TransactionId { get; init; }

    /// <summary>When it was paid for.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>The store it was bought in: <c>Test Store</c>.</summary>
    public required string Store { get; init; }

    /// <summary>
    /// The store's signed proof of it, as the store gives it, for the game's server to check with the
    /// store before it grants; empty where the store gives none.
    /// </summary>
    public string Receipt { get; init; } = string.Empty;

    /// <summary>The player's account it was bought for, as <see cref="Purchases.Account"/> said; null where none was.</summary>
    public Guid? Account { get; init; }

    /// <summary>How much of <paramref name="reward"/> it gives: 0 where it gives none.</summary>
    public int AmountOf(RewardKey reward) => Gives.Where(given => given.Reward == reward).Sum(given => given.Amount);
}

/// <summary>A product as the store sells it now: its title, description and price in the player's own currency.</summary>
public sealed record ProductInfo
{
    /// <summary>The product, as code names it.</summary>
    public required ProductKey Product { get; init; }

    /// <summary>What the store knows it by.</summary>
    public required string Id { get; init; }

    /// <summary>What buying it gives.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>Its title, in the player's language, as the store has it.</summary>
    public required string Title { get; init; }

    /// <summary>What it is, in the player's language, as the store has it; empty where it has nothing.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>What it costs, written as the store shows it to the player: <c>$0.99</c>. What to show in a shop.</summary>
    public required string Price { get; init; }

    /// <summary>What it costs, as a number in <see cref="Currency"/>.</summary>
    public required decimal Amount { get; init; }

    /// <summary>The currency it costs in, by its three-letter code: <c>USD</c>.</summary>
    public required string Currency { get; init; }
}

/// <summary>A product the player owns: a non-consumable bought, or a subscription that runs.</summary>
public sealed record OwnedProduct
{
    /// <summary>The product, as code names it.</summary>
    public required ProductKey Product { get; init; }

    /// <summary>What the store knows it by.</summary>
    public required string ProductId { get; init; }

    /// <summary>What buying it gave.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>The rewards it gives, as Project Settings > Purchases says: those the player has while they own it.</summary>
    public IReadOnlyList<RewardAmount> Gives { get; init; } = [];

    /// <summary>The store's id of the purchase that gave it.</summary>
    public required string TransactionId { get; init; }

    /// <summary>When it was bought.</summary>
    public required DateTimeOffset Bought { get; init; }

    /// <summary>When a subscription runs out unless it is renewed; null for a non-consumable, or where the store doesn't say.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Whether a subscription is renewed as it runs out; false for a non-consumable.</summary>
    public bool Renews { get; init; }

    /// <summary>The store's signed proof of it, for the game's server; empty where the store gives none.</summary>
    public string Receipt { get; init; } = string.Empty;
}

/// <summary>Whether the player owns a product, as far as the store could say.</summary>
public enum Ownership
{
    /// <summary>
    /// The store couldn't be asked: offline, or not signed in. Not that it isn't owned: keep what the
    /// game last knew, and ask again later.
    /// </summary>
    Unknown,

    /// <summary>Not owned: never bought, refunded, a subscription run out, or a consumable, which is never owned.</summary>
    NotOwned,

    /// <summary>Owned: a non-consumable bought, or a subscription that runs.</summary>
    Owned,
}

/// <summary>What <see cref="Purchases.Products"/> found the store sells now.</summary>
/// <param name="Products">The products the store sells, in the order Project Settings > Purchases lists them; those it doesn't sell are left out.</param>
/// <param name="Failure">Why the store couldn't be asked; null where it was.</param>
public sealed record ProductsResult(IReadOnlyList<ProductInfo> Products, PurchaseFailure? Failure = null)
{
    /// <summary>The store's listing of <paramref name="product"/>, or null where it doesn't sell it or couldn't be asked.</summary>
    public ProductInfo? Of(ProductKey product) => Products.FirstOrDefault(info => info.Product == product);
}

/// <summary>How a <see cref="Purchases.Buy"/> ended.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Purchase">The purchase, where it was bought; null otherwise.</param>
/// <param name="Failure">Why it couldn't be bought, where it failed; null otherwise.</param>
public sealed record BuyResult(BuyOutcome Outcome, Purchase? Purchase = null, PurchaseFailure? Failure = null)
{
    /// <summary>
    /// Whether a purchase bought was granted before <c>Buy</c> returned. False where the game's
    /// handler threw, or none was given yet: then the purchase waits, unfinished, and comes to the
    /// handler again, at the latest when the game next starts.
    /// </summary>
    public bool Granted { get; init; }
}

/// <summary>What the player owns, as <see cref="Purchases.Owned"/> or <see cref="Purchases.Restore"/> found.</summary>
/// <param name="Products">What they own: non-consumables and subscriptions that run.</param>
/// <param name="Failure">Why the store couldn't be asked; null where it was. Where it couldn't, nothing is known to be owned or not.</param>
public sealed record OwnedResult(IReadOnlyList<OwnedProduct> Products, PurchaseFailure? Failure = null)
{
    /// <summary>Whether the store was asked: false where it couldn't be, and nothing is known.</summary>
    public bool Known => Failure is null;

    /// <summary>Whether <paramref name="product"/> is owned: unknown where the store couldn't be asked.</summary>
    public Ownership Of(ProductKey product) =>
        !Known ? Ownership.Unknown
        : Products.Any(owned => owned.Product == product) ? Ownership.Owned
        : Ownership.NotOwned;

    /// <summary>
    /// Whether the player has <paramref name="reward"/> through a product they own that gives it - no
    /// ads, through No Ads or a Starter Pack - unknown where the store couldn't be asked. A
    /// consumable's rewards are the game's to keep, and never counted here.
    /// </summary>
    public Ownership Of(RewardKey reward) =>
        !Known ? Ownership.Unknown
        : Products.Any(owned => owned.Gives.Any(given => given.Reward == reward)) ? Ownership.Owned
        : Ownership.NotOwned;
}
