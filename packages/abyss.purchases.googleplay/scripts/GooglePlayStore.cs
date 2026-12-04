namespace Abyss.Purchases.GooglePlay;

/// <summary>What the store asks of Google Play Billing: the package's Java on a phone (<c>PlayBilling</c>), a stand-in in its tests.</summary>
internal interface IPlayBilling
{
    /// <summary>Reaches Google Play Billing.</summary>
    Task<PlayResult> Connect();

    /// <summary>The products of <paramref name="query"/> as Google Play sells them now.</summary>
    Task<PlayProducts> Products(PlayQuery query);

    /// <summary>Shows Google Play's purchase of a product, a subscription's at a base plan and offer, for an account or none; answered with the purchases it ended with.</summary>
    Task<PlayPurchases> Buy(string id, string type, string? basePlan, string? offer, string? account);

    /// <summary>Finishes a purchase by its token: a consumable consumed, anything else acknowledged.</summary>
    Task<PlayResult> Finish(string token, bool consume);

    /// <summary>What the player has bought and Google Play keeps: unconsumed products and running subscriptions.</summary>
    Task<PlayPurchases> Owned();
}

/// <summary>A purchase Google Play reported: the token it is finished by besides what every store's has.</summary>
/// <param name="Product">What was bought.</param>
/// <param name="TransactionId">Google Play's order id, or its token where it has none.</param>
/// <param name="Time">When it was made.</param>
/// <param name="Token">The token Google Play finishes it by.</param>
internal sealed record GooglePlayPurchase(StoreProduct Product, string TransactionId, DateTimeOffset Time, string Token)
    : StorePurchase(Product, TransactionId, Time);

/// <summary>
/// Google Play as a store of Purchases: the products of Project Settings > Purchases sold by their ids
/// through Google Play Billing, on Android.
/// </summary>
/// <remarks>
/// <para>
/// A consumable is finished by consuming it, anything else by acknowledging it, as Google Play
/// refunds a purchase not acknowledged in three days. A purchase's <see cref="StorePurchase.Receipt"/>
/// is its token, which a game's server checks with the Google Play Developer API. A pending purchase
/// is <see cref="BuyOutcome.Deferred"/>, and arrives once it is paid for.
/// </para>
/// <para>
/// Google Play keeps every purchase on each of the player's devices, so <see cref="Restore"/> is
/// <see cref="Owned"/>.
/// </para>
/// </remarks>
internal sealed class GooglePlayStore(IPlayBilling billing, Func<GooglePlaySettings> settings, bool runsHere) : IPurchaseStore
{
    private IReadOnlyList<StoreProduct> _products = [];
    private IStoreEvents? _events;

    /// <inheritdoc/>
    public string Name => "Google Play";

    /// <inheritdoc/>
    public bool RunsHere { get; } = runsHere;

    /// <inheritdoc/>
    public async Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping)
    {
        _products = products;
        _events = events;
        PlayResult connected = await billing.Connect().WaitAsync(stopping);
        if (Failure(connected.Code, connected.Message) is { } failure)
        {
            return failure;
        }

        // Those left unfinished as the game last ran, which a failed ask tells at the next.
        PlayPurchases held = await billing.Owned().WaitAsync(stopping);
        if (held.Code == PlayCodes.Ok)
        {
            Tell(held);
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<ProductsResult> Products(CancellationToken stopping)
    {
        var query = new PlayQuery(
            [.. _products.Where(product => product.Kind != ProductKind.Subscription).Select(product => product.Id)],
            [.. _products.Where(product => product.Kind == ProductKind.Subscription).Select(product => product.Id)]);
        PlayProducts answer = await billing.Products(query).WaitAsync(stopping);
        if (Failure(answer.Code, answer.Message) is { } failure)
        {
            return new ProductsResult([], failure);
        }

        var sold = new List<ProductInfo>();
        foreach (StoreProduct product in _products)
        {
            if (answer.Products?.FirstOrDefault(listed => listed.Id == product.Id) is not { } listed || OfferOf(product, listed) is not { } offer)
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
                Price = offer.Price,
                Amount = offer.Micros / 1_000_000m,
                Currency = offer.Currency,
            });
        }

        return new ProductsResult(sold);
    }

    /// <inheritdoc/>
    public async Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(product);
        (string? plan, string? offer) = product.Kind == ProductKind.Subscription ? PlanOf(product) : (null, null);
        string type = product.Kind == ProductKind.Subscription ? "subs" : "inapp";
        PlayPurchases answer = await billing.Buy(product.Id, type, plan, offer, account?.ToString("N")).WaitAsync(stopping);
        if (answer.Code == PlayCodes.UserCanceled)
        {
            return new StoreBuy(BuyOutcome.Cancelled);
        }

        if (Failure(answer.Code, answer.Message) is { } failure)
        {
            return new StoreBuy(BuyOutcome.Failed, Failure: failure);
        }

        GooglePlayPurchase? bought = null;
        bool pending = false;
        foreach (PlayPurchase each in answer.Purchases ?? [])
        {
            if (!each.Products.Contains(product.Id))
            {
                // Another, paid for as this one was bought: told as any that arrives.
                Tell(each);
            }
            else if (each.State == PlayCodes.Purchased)
            {
                bought = PurchaseOf(product, each);
            }
            else if (each.State == PlayCodes.Pending)
            {
                pending = true;
            }
        }

        return bought is not null ? new StoreBuy(BuyOutcome.Bought, bought)
            : pending ? new StoreBuy(BuyOutcome.Deferred)
            : new StoreBuy(BuyOutcome.Failed, Failure: new PurchaseFailure(PurchaseError.Other, $"Google Play ended the purchase with no purchase of {product.Id}"));
    }

    /// <inheritdoc/>
    public async Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        if (purchase is not GooglePlayPurchase bought)
        {
            return new PurchaseFailure(PurchaseError.Other, $"{purchase.TransactionId} was not bought in Google Play");
        }

        PlayResult answer = await billing.Finish(bought.Token, bought.Product.Kind == ProductKind.Consumable).WaitAsync(stopping);
        return Failure(answer.Code, answer.Message);
    }

    /// <inheritdoc/>
    public async Task<OwnedResult> Owned(CancellationToken stopping)
    {
        PlayPurchases answer = await billing.Owned().WaitAsync(stopping);
        if (Failure(answer.Code, answer.Message) is { } failure)
        {
            return new OwnedResult([], failure);
        }

        Tell(answer);
        var owned = new List<OwnedProduct>();
        foreach (PlayPurchase each in (answer.Purchases ?? []).Where(each => each.State == PlayCodes.Purchased))
        {
            foreach (StoreProduct product in each.Products.Select(ProductOf).OfType<StoreProduct>().Where(product => product.Kind != ProductKind.Consumable))
            {
                owned.Add(new OwnedProduct
                {
                    Product = product.Key,
                    ProductId = product.Id,
                    Kind = product.Kind,
                    TransactionId = TransactionOf(each),
                    Bought = TimeOf(each),
                    Renews = product.Kind == ProductKind.Subscription && each.Renewing,
                    Receipt = each.Token,
                });
            }
        }

        return new OwnedResult(owned);
    }

    /// <inheritdoc/>
    public Task<OwnedResult> Restore(CancellationToken stopping) => Owned(stopping);

    /// <summary>Purchases Google Play told of outside a purchase the game started, at the next frame: those paid for arrive.</summary>
    internal void Updated(PlayPurchases update)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.Code == PlayCodes.Ok)
        {
            Tell(update);
        }
    }

    /// <summary>What a Google Play response code means to Purchases; null for one that went through.</summary>
    internal static PurchaseFailure? Failure(int code, string message) => code switch
    {
        PlayCodes.Ok => null,
        PlayCodes.ServiceDisconnected or PlayCodes.ServiceUnavailable or PlayCodes.NetworkError or PlayCodes.ServiceTimeout =>
            new(PurchaseError.NotConnected, Said("Google Play could not be reached", message)),
        PlayCodes.BillingUnavailable or PlayCodes.FeatureNotSupported =>
            new(PurchaseError.NotAllowed, Said("Google Play Billing is not available on this device or for this account", message)),
        PlayCodes.ItemUnavailable => new(PurchaseError.UnknownProduct, Said("Google Play does not sell it to this app", message)),
        PlayCodes.ItemAlreadyOwned => new(PurchaseError.AlreadyOwned, Said("The player owns it already", message)),
        PlayCodes.UserCanceled => new(PurchaseError.Cancelled, Said("The player canceled it", message)),
        PlayCodes.Busy => new(PurchaseError.Busy, Said("A purchase is under way", message)),
        PlayCodes.Error => new(PurchaseError.Other, Said("Google Play failed", message)) { CanRetry = true },
        _ => new(PurchaseError.Other, Said($"Google Play answered {code}", message)),
    };

    private static string Said(string what, string message) => message.Length == 0 ? what : $"{what}: {message}";

    /// <summary>The base plan and offer a subscription is bought with: Project Settings > Purchases > Google Play's, else none, its first base plan's own.</summary>
    private (string? Plan, string? Offer) PlanOf(StoreProduct product) =>
        settings().Subscriptions.FirstOrDefault(each => each.Product == product.Key) is { } chosen
            ? (chosen.BasePlan, chosen.Offer.Length > 0 ? chosen.Offer : null)
            : (null, null);

    /// <summary>The price a product is sold at: a one-time product's own, a subscription's base plan and offer's.</summary>
    private PlayOffer? OfferOf(StoreProduct product, PlayProduct listed)
    {
        if (product.Kind != ProductKind.Subscription)
        {
            return listed.Offers.FirstOrDefault();
        }

        (string? plan, string? offer) = PlanOf(product);
        return listed.Offers.FirstOrDefault(each => plan is null ? each.Offer is null : each.BasePlan == plan && each.Offer == offer);
    }

    private StoreProduct? ProductOf(string id) => _products.FirstOrDefault(product => product.Id == id);

    /// <summary>Each purchase paid for and not finished, told to the events: a consumable not consumed, anything else not acknowledged.</summary>
    private void Tell(PlayPurchases answer)
    {
        foreach (PlayPurchase each in answer.Purchases ?? [])
        {
            Tell(each);
        }
    }

    private void Tell(PlayPurchase each)
    {
        if (_events is null || each.State != PlayCodes.Purchased)
        {
            return;
        }

        foreach (StoreProduct product in each.Products.Select(ProductOf).OfType<StoreProduct>())
        {
            if (product.Kind == ProductKind.Consumable || !each.Acknowledged)
            {
                _events.Arrived(PurchaseOf(product, each));
            }
        }
    }

    private static GooglePlayPurchase PurchaseOf(StoreProduct product, PlayPurchase each) =>
        new(product, TransactionOf(each), TimeOf(each), each.Token)
        {
            Receipt = each.Token,
            Account = Guid.TryParseExact(each.Account, "N", out Guid account) ? account : null,
        };

    private static string TransactionOf(PlayPurchase each) => string.IsNullOrEmpty(each.OrderId) ? each.Token : each.OrderId;

    private static DateTimeOffset TimeOf(PlayPurchase each) => DateTimeOffset.FromUnixTimeMilliseconds(each.Time);
}
