namespace Abyss.Purchases;

/// <summary>A product of Project Settings > Purchases as a store is handed it: what code calls it, its id and its kind.</summary>
/// <param name="Key">What code calls it.</param>
/// <param name="Id">What the store knows it by.</param>
/// <param name="Kind">What buying it gives, which decides how the store finishes a purchase of it.</param>
public sealed record StoreProduct(ProductKey Key, string Id, ProductKind Kind);

/// <summary>
/// A purchase as a store reports it: paid for, and not yet finished. A store may derive its own, to
/// keep what it finishes the purchase with; the same object is handed back to
/// <see cref="IPurchaseStore.Finish"/>.
/// </summary>
/// <param name="Product">What was bought, as the store was handed it.</param>
/// <param name="TransactionId">The store's own id of this purchase, never the same for two.</param>
/// <param name="Time">When it was paid for.</param>
public record StorePurchase(StoreProduct Product, string TransactionId, DateTimeOffset Time)
{
    /// <summary>The store's signed proof of it, for a game's server; empty where it has none.</summary>
    public string Receipt { get; init; } = string.Empty;

    /// <summary>The player's account it was bought for; null where none was said.</summary>
    public Guid? Account { get; init; }
}

/// <summary>How a store's <see cref="IPurchaseStore.Buy"/> ended.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Purchase">The purchase, where it was bought: paid for and not yet finished.</param>
/// <param name="Failure">Why it couldn't be bought, where it failed.</param>
public sealed record StoreBuy(BuyOutcome Outcome, StorePurchase? Purchase = null, PurchaseFailure? Failure = null);

/// <summary>
/// What a store tells the game of between calls: a purchase that arrived, and owning that changed.
/// Safe from any thread: what it is told is taken to the engine thread.
/// </summary>
public interface IStoreEvents
{
    /// <summary>
    /// A purchase is paid for and not finished: one left unfinished as the game last ran, one whose
    /// payment came through after it was deferred, one bought outside the game. Granted unless it
    /// was already, and finished; telling it again grants nothing twice.
    /// </summary>
    void Arrived(StorePurchase purchase);

    /// <summary>What the player owns changed outside a purchase: a refund, a subscription run out or renewed.</summary>
    void OwnershipChanged();
}

/// <summary>
/// A store that sells a game's products: what a store's package gives <see cref="Purchases.AddStore"/>
/// as its plugin builds. The game never calls it; <see cref="Purchases"/> does, on the engine thread.
/// </summary>
/// <remarks>
/// <para>
/// A store reports what went wrong as a <see cref="PurchaseFailure"/> rather than throwing; one that
/// throws is taken as <see cref="PurchaseError.Other"/>. A call that fails with
/// <see cref="PurchaseError.NotConnected"/> has <see cref="Connect"/> called again before the next.
/// </para>
/// <para>
/// <c>stopping</c> is canceled as the game stops; what is waiting on the store then is let go of.
/// </para>
/// </remarks>
public interface IPurchaseStore
{
    /// <summary>What the store is called, as purchases say they were bought in it: <c>Test Store</c>.</summary>
    string Name { get; }

    /// <summary>Whether it sells where the game runs now: a phone store on its own phones only.</summary>
    bool RunsHere { get; }

    /// <summary>
    /// Reaches the store, to sell <paramref name="products"/>: called before anything else, and again
    /// after a call failed as <see cref="PurchaseError.NotConnected"/>. Once it is reached, every
    /// purchase paid for and not finished is told to <paramref name="events"/>, which is told of each
    /// that arrives later, until <paramref name="stopping"/>.
    /// </summary>
    /// <returns>Null where it was reached; why not, where it wasn't.</returns>
    Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping);

    /// <summary>The products as the store sells them now, with their prices in the player's currency.</summary>
    Task<ProductsResult> Products(CancellationToken stopping);

    /// <summary>
    /// Buys <paramref name="product"/>, asking the player as the store does. A purchase bought is
    /// handed back unfinished, and finished once the game granted it.
    /// </summary>
    /// <param name="product">What to buy.</param>
    /// <param name="account">The player's account to tie it to, with nothing personal in it; null for none.</param>
    /// <param name="stopping">Canceled as the game stops.</param>
    Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping);

    /// <summary>
    /// Finishes a purchase the game granted: a consumable used up, so it can be bought again; anything
    /// else kept as the player's. Until then the store tells of it again.
    /// </summary>
    /// <returns>Null where it was finished; why not, where it wasn't.</returns>
    Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping);

    /// <summary>What the player owns, as the store says now.</summary>
    Task<OwnedResult> Owned(CancellationToken stopping);

    /// <summary>
    /// What the player owns, after asking the store to send what they bought on other devices and
    /// before: what a Restore Purchases button does, which may ask the player to sign in.
    /// Unfinished purchases it finds are told to the events.
    /// </summary>
    Task<OwnedResult> Restore(CancellationToken stopping);
}
