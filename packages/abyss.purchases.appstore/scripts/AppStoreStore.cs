using System.Globalization;

namespace Abyss.Purchases.AppStore;

/// <summary>What the store asks of StoreKit 2: the package's Swift on an iPhone or an iPad (<c>AppStoreKit</c>), a stand-in in its tests.</summary>
internal interface IStoreKit
{
    /// <summary>Starts listening for transactions, and answers those unfinished.</summary>
    Task<AppStoreTransactions> Connect();

    /// <summary>The products of <paramref name="ids"/> as the App Store sells them now.</summary>
    Task<AppStoreProducts> Products(List<string> ids);

    /// <summary>Shows the App Store's purchase of a product, for an account's UUID or none.</summary>
    Task<AppStoreBuying> Buy(string id, string? account);

    /// <summary>Finishes an unfinished transaction by its id.</summary>
    Task<AppStoreFinished> Finish(string id);

    /// <summary>What the player is entitled to now: non-consumables and subscriptions that run.</summary>
    Task<AppStoreTransactions> Owned();

    /// <summary>Asks the App Store for the player's purchases, then answers what they own.</summary>
    Task<AppStoreTransactions> Restore();
}

/// <summary>A purchase the App Store reported, finished by its transaction's id.</summary>
/// <param name="Product">What was bought.</param>
/// <param name="TransactionId">The transaction's id.</param>
/// <param name="Time">When it was paid for.</param>
internal sealed record AppStorePurchase(StoreProduct Product, string TransactionId, DateTimeOffset Time)
    : StorePurchase(Product, TransactionId, Time);

/// <summary>
/// The App Store as a store of Purchases: the products of Project Settings > Purchases sold by their ids
/// through StoreKit 2, on an iPhone or an iPad.
/// </summary>
/// <remarks>
/// <para>
/// A purchase's <see cref="StorePurchase.Receipt"/> is its transaction's signed JWS, which a game's
/// server checks with the App Store Server API, and its account the transaction's app account token.
/// A purchase waiting for approval, by Ask to Buy, is <see cref="BuyOutcome.Deferred"/>, and arrives
/// once it is approved.
/// </para>
/// <para>
/// A subscription's renewal is a transaction of its own, which StoreKit's side finishes as it comes:
/// the purchase it renews was granted, so it is told as a change of what the player owns, as are a
/// refund and a revoked share. What a family member shares with the player is owned.
/// </para>
/// </remarks>
internal sealed class AppStoreStore(IStoreKit kit, bool runsHere) : IPurchaseStore
{
    private IReadOnlyList<StoreProduct> _products = [];
    private IStoreEvents? _events;

    /// <inheritdoc/>
    public string Name => "App Store";

    /// <inheritdoc/>
    public bool RunsHere { get; } = runsHere;

    /// <inheritdoc/>
    public async Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping)
    {
        _products = products;
        _events = events;
        AppStoreTransactions unfinished = await kit.Connect().WaitAsync(stopping);
        if (Failure(unfinished.Failure) is { } failure)
        {
            return failure;
        }

        foreach (AppStoreTransaction each in unfinished.Transactions)
        {
            Tell(each);
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<ProductsResult> Products(CancellationToken stopping)
    {
        AppStoreProducts answer = await kit.Products([.. _products.Select(product => product.Id)]).WaitAsync(stopping);
        if (Failure(answer.Failure) is { } failure)
        {
            return new ProductsResult([], failure);
        }

        var sold = new List<ProductInfo>();
        foreach (StoreProduct product in _products)
        {
            if (answer.Products.FirstOrDefault(listed => listed.Id == product.Id) is not { } listed)
            {
                continue;
            }

            sold.Add(new ProductInfo
            {
                Product = product.Key,
                Id = product.Id,
                Kind = product.Kind,
                Title = listed.Name,
                Description = listed.Description,
                Price = listed.Price,
                Amount = decimal.TryParse(listed.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal amount) ? amount : 0m,
                Currency = listed.Currency,
            });
        }

        return new ProductsResult(sold);
    }

    /// <inheritdoc/>
    public async Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(product);
        AppStoreBuying answer = await kit.Buy(product.Id, account?.ToString("D")).WaitAsync(stopping);
        return answer.Outcome switch
        {
            AppStoreKinds.Bought when answer.Transaction is { } bought => new StoreBuy(BuyOutcome.Bought, PurchaseOf(product, bought)),
            AppStoreKinds.Pending => new StoreBuy(BuyOutcome.Deferred),
            AppStoreKinds.Cancelled => new StoreBuy(BuyOutcome.Cancelled),
            _ => new StoreBuy(BuyOutcome.Failed, Failure: Failure(answer.Failure) ?? new PurchaseFailure(PurchaseError.Other, $"The App Store ended the purchase with no purchase of {product.Id}")),
        };
    }

    /// <inheritdoc/>
    public async Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        if (purchase is not AppStorePurchase bought)
        {
            return new PurchaseFailure(PurchaseError.Other, $"{purchase.TransactionId} was not bought in the App Store");
        }

        AppStoreFinished answer = await kit.Finish(bought.TransactionId).WaitAsync(stopping);
        return Failure(answer.Failure);
    }

    /// <inheritdoc/>
    public async Task<OwnedResult> Owned(CancellationToken stopping) => OwnedOf(await kit.Owned().WaitAsync(stopping));

    /// <inheritdoc/>
    public async Task<OwnedResult> Restore(CancellationToken stopping) => OwnedOf(await kit.Restore().WaitAsync(stopping));

    /// <summary>A transaction StoreKit told of outside a purchase the game started, at the next frame.</summary>
    internal void Updated(AppStoreTransaction update)
    {
        ArgumentNullException.ThrowIfNull(update);
        Tell(update);
    }

    /// <summary>What a failure of StoreKit's means to Purchases; null for none.</summary>
    internal static PurchaseFailure? Failure(AppStoreFailure? failure) => failure?.Kind switch
    {
        null => null,
        AppStoreKinds.NotConnected => new(PurchaseError.NotConnected, Said("The App Store could not be reached", failure.Message)),
        AppStoreKinds.NotAllowed => new(PurchaseError.NotAllowed, Said("Purchases are not allowed on this device or for this account", failure.Message)),
        AppStoreKinds.UnknownProduct => new(PurchaseError.UnknownProduct, Said("The App Store does not sell it to this app", failure.Message)),
        AppStoreKinds.Cancelled => new(PurchaseError.Cancelled, Said("The player canceled it", failure.Message)),
        AppStoreKinds.Unverified => new(PurchaseError.Unverified, Said("The App Store's signature of it didn't check out", failure.Message)),
        _ => new(PurchaseError.Other, Said("The App Store failed", failure.Message)),
    };

    private static string Said(string what, string message) => message.Length == 0 ? what : $"{what}: {message}";

    /// <summary>What the player owns of the game's products: neither a consumable nor one Apple took back.</summary>
    private OwnedResult OwnedOf(AppStoreTransactions answer)
    {
        if (Failure(answer.Failure) is { } failure)
        {
            return new OwnedResult([], failure);
        }

        var owned = new List<OwnedProduct>();
        foreach (AppStoreTransaction each in answer.Transactions.Where(each => !each.Revoked))
        {
            if (ProductOf(each.ProductId) is not { Kind: not ProductKind.Consumable } product)
            {
                continue;
            }

            owned.Add(new OwnedProduct
            {
                Product = product.Key,
                ProductId = product.Id,
                Kind = product.Kind,
                TransactionId = each.Id,
                Bought = DateTimeOffset.FromUnixTimeMilliseconds(each.Time),
                Expires = each.Expires is { } expires ? DateTimeOffset.FromUnixTimeMilliseconds(expires) : null,
                Renews = product.Kind == ProductKind.Subscription && each.Renews,
                Receipt = each.Jws,
            });
        }

        return new OwnedResult(owned);
    }

    private StoreProduct? ProductOf(string id) => _products.FirstOrDefault(product => product.Id == id);

    /// <summary>
    /// A transaction told to the events: one paid for and not finished arrives; a renewal, a refund or
    /// a share taken back changes what the player owns.
    /// </summary>
    private void Tell(AppStoreTransaction each)
    {
        if (_events is null || ProductOf(each.ProductId) is not { } product)
        {
            return;
        }

        if (each.Revoked || each.Renewal)
        {
            _events.OwnershipChanged();
            return;
        }

        _events.Arrived(PurchaseOf(product, each));
    }

    private static AppStorePurchase PurchaseOf(StoreProduct product, AppStoreTransaction each) =>
        new(product, each.Id, DateTimeOffset.FromUnixTimeMilliseconds(each.Time))
        {
            Receipt = each.Jws,
            Account = Guid.TryParse(each.Account, out Guid account) ? account : null,
        };
}
