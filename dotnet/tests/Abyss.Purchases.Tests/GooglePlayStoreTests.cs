using Abyss.Purchases.GooglePlay;

namespace Abyss.Purchases.Tests;

/// <summary>
/// The Google Play store against a stand-in for Google Play Billing answering as its library does:
/// its response codes said as Purchases' failures; the purchases paid for and not finished told as
/// it connects and as they arrive later; products in the order of Project Settings, at their prices
/// in micros, a subscription at the base plan and offer its page names; a pending purchase deferred;
/// a consumable consumed and anything else acknowledged; and what is owned, without consumables.
/// </summary>
public sealed class GooglePlayStoreTests
{
    private static readonly StoreProduct Gems = new(new ProductKey("Gems100"), "gems_100", ProductKind.Consumable);
    private static readonly StoreProduct NoAds = new(new ProductKey("NoAds"), "no_ads", ProductKind.NonConsumable);
    private static readonly StoreProduct Season = new(new ProductKey("Season"), "season", ProductKind.Subscription);

    private readonly FakeBilling _billing = new();
    private readonly Arrivals _arrived = new();
    private readonly GooglePlaySettings _settings = new();

    private GooglePlayStore Store() => new(_billing, () => _settings, runsHere: true);

    private async Task<GooglePlayStore> Connected()
    {
        GooglePlayStore store = Store();
        Assert.Null(await store.Connect([Gems, NoAds, Season], _arrived, CancellationToken.None));
        return store;
    }

    /// <summary>Each of Google Play's response codes is the failure Purchases knows, with Google's message; OK is none.</summary>
    [Fact]
    public void ResponseCodesAreFailures()
    {
        Assert.Null(GooglePlayStore.Failure(PlayCodes.Ok, string.Empty));
        Assert.Equal(PurchaseError.NotConnected, GooglePlayStore.Failure(PlayCodes.ServiceDisconnected, string.Empty)!.Error);
        Assert.Equal(PurchaseError.NotConnected, GooglePlayStore.Failure(PlayCodes.NetworkError, string.Empty)!.Error);
        Assert.Equal(PurchaseError.NotAllowed, GooglePlayStore.Failure(PlayCodes.BillingUnavailable, string.Empty)!.Error);
        Assert.Equal(PurchaseError.UnknownProduct, GooglePlayStore.Failure(PlayCodes.ItemUnavailable, string.Empty)!.Error);
        Assert.Equal(PurchaseError.AlreadyOwned, GooglePlayStore.Failure(PlayCodes.ItemAlreadyOwned, string.Empty)!.Error);
        Assert.Equal(PurchaseError.Busy, GooglePlayStore.Failure(PlayCodes.Busy, string.Empty)!.Error);
        PurchaseFailure failed = GooglePlayStore.Failure(PlayCodes.Error, "Server error")!;
        Assert.Equal((PurchaseError.Other, true, "Google Play failed: Server error"), (failed.Error, failed.CanRetry, failed.Message));
        Assert.Equal("Google Play answered 99", GooglePlayStore.Failure(99, string.Empty)!.Message);
    }

    /// <summary>
    /// Connected, it tells each purchase paid for and not finished: a consumable not consumed, a
    /// non-consumable not acknowledged; not one acknowledged, pending, or of a product the game does not sell.
    /// </summary>
    [Fact]
    public async Task ConnectingTellsWhatWasLeftUnfinished()
    {
        _billing.Held =
        [
            Bought("gems_100", "t1", acknowledged: false),
            Bought("no_ads", "t2", acknowledged: false),
            Bought("season", "t3", acknowledged: true),
            Bought("no_ads", "t4", state: PlayCodes.Pending),
            Bought("unknown", "t5"),
        ];
        await Connected();
        Assert.Equal(["gems_100 t1", "no_ads t2"], _arrived.Said);

        _billing.Connecting = new PlayResult(PlayCodes.BillingUnavailable, "Not signed in");
        PurchaseFailure? failed = await Store().Connect([Gems], _arrived, CancellationToken.None);
        Assert.Equal(PurchaseError.NotAllowed, failed!.Error);
        Assert.EndsWith("Not signed in", failed.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Products are asked for by kind and listed in the order the game lists them, at their prices; a
    /// subscription at its first base plan's own price, or the base plan and offer its page names; one
    /// Google Play does not sell left out.
    /// </summary>
    [Fact]
    public async Task ProductsAreListedAtTheirPrices()
    {
        GooglePlayStore store = await Connected();
        _billing.Listed =
        [
            new PlayProduct("season", "subs", "Season Pass", "Every level", [
                new PlayOffer("monthly", "intro", "tok-intro", "$0.99", 990_000, "USD"),
                new PlayOffer("monthly", null, "tok-monthly", "$4.99", 4_990_000, "USD"),
                new PlayOffer("yearly", null, "tok-yearly", "$39.99", 39_990_000, "USD"),
            ]),
            new PlayProduct("gems_100", "inapp", "100 Gems", "A pile", [new PlayOffer(null, null, null, "$1.99", 1_990_000, "USD")]),
        ];

        ProductsResult listed = await store.Products(CancellationToken.None);
        Assert.Null(listed.Failure);
        Assert.Equal(["gems_100", "no_ads"], _billing.Asked!.Inapp);
        Assert.Equal(["season"], _billing.Asked.Subs);
        Assert.Equal(["Gems100", "Season"], listed.Products.Select(product => product.Product.Name));
        ProductInfo gems = listed.Of(Gems.Key)!;
        Assert.Equal(("100 Gems", "A pile", "$1.99", 1.99m, "USD"), (gems.Title, gems.Description, gems.Price, gems.Amount, gems.Currency));
        Assert.Equal("$4.99", listed.Of(Season.Key)!.Price);

        _settings.Subscriptions = [new GooglePlaySubscription { Product = Season.Key, BasePlan = "monthly", Offer = "intro" }];
        Assert.Equal(0.99m, (await store.Products(CancellationToken.None)).Of(Season.Key)!.Amount);
        _settings.Subscriptions = [new GooglePlaySubscription { Product = Season.Key, BasePlan = "yearly" }];
        Assert.Equal("$39.99", (await store.Products(CancellationToken.None)).Of(Season.Key)!.Price);

        _billing.ProductsCode = PlayCodes.NetworkError;
        Assert.Equal(PurchaseError.NotConnected, (await store.Products(CancellationToken.None)).Failure!.Error);
    }

    /// <summary>
    /// A purchase paid for is bought, by Google Play's order id, its token its receipt, for the account
    /// asked; a pending one deferred; one the player canceled canceled; one owned already a failure; and
    /// another paid for meanwhile told as it arrives. A subscription is bought at its page's base plan and offer.
    /// </summary>
    [Fact]
    public async Task BuyingEndsAsGooglePlaySays()
    {
        GooglePlayStore store = await Connected();
        var account = Guid.NewGuid();
        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("gems_100", "tok", orderId: "GPA.1", account: account.ToString("N")), Bought("no_ads", "other")]);
        StoreBuy bought = await store.Buy(Gems, account, CancellationToken.None);
        Assert.Equal(BuyOutcome.Bought, bought.Outcome);
        Assert.Equal(("GPA.1", "tok", account), (bought.Purchase!.TransactionId, bought.Purchase.Receipt, bought.Purchase.Account));
        Assert.Equal(("gems_100", "inapp", (string?)null, (string?)null, account.ToString("N")), _billing.Buying);
        Assert.Equal(["no_ads other"], _arrived.Said);

        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("gems_100", "tok", state: PlayCodes.Pending, orderId: null)]);
        Assert.Equal(BuyOutcome.Deferred, (await store.Buy(Gems, null, CancellationToken.None)).Outcome);
        _billing.Bought = new PlayPurchases(PlayCodes.UserCanceled, string.Empty, null);
        Assert.Equal(BuyOutcome.Cancelled, (await store.Buy(Gems, null, CancellationToken.None)).Outcome);
        _billing.Bought = new PlayPurchases(PlayCodes.ItemAlreadyOwned, string.Empty, null);
        StoreBuy owned = await store.Buy(NoAds, null, CancellationToken.None);
        Assert.Equal((BuyOutcome.Failed, PurchaseError.AlreadyOwned), (owned.Outcome, owned.Failure!.Error));
        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, []);
        Assert.Equal(BuyOutcome.Failed, (await store.Buy(Gems, null, CancellationToken.None)).Outcome);

        _settings.Subscriptions = [new GooglePlaySubscription { Product = Season.Key, BasePlan = "monthly", Offer = "intro" }];
        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("season", "sub")]);
        Assert.Equal(BuyOutcome.Bought, (await store.Buy(Season, null, CancellationToken.None)).Outcome);
        Assert.Equal(("season", "subs", "monthly", "intro", (string?)null), _billing.Buying);
    }

    /// <summary>A consumable is finished by consuming it, anything else by acknowledging it, by its token; a failure said as Purchases' own.</summary>
    [Fact]
    public async Task FinishingConsumesOrAcknowledges()
    {
        GooglePlayStore store = await Connected();
        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("gems_100", "gems-token")]);
        StorePurchase gems = (await store.Buy(Gems, null, CancellationToken.None)).Purchase!;
        Assert.Null(await store.Finish(gems, CancellationToken.None));
        Assert.Equal(("gems-token", true), _billing.Finished);

        _billing.Bought = new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("no_ads", "ads-token")]);
        StorePurchase noAds = (await store.Buy(NoAds, null, CancellationToken.None)).Purchase!;
        _billing.Finishing = new PlayResult(PlayCodes.ServiceUnavailable, string.Empty);
        Assert.Equal(PurchaseError.NotConnected, (await store.Finish(noAds, CancellationToken.None))!.Error);
        Assert.Equal(("ads-token", false), _billing.Finished);

        Assert.Equal(PurchaseError.Other, (await store.Finish(new StorePurchase(Gems, "elsewhere", DateTimeOffset.UnixEpoch), CancellationToken.None))!.Error);
    }

    /// <summary>
    /// What is owned is each non-consumable and subscription paid for, a subscription renewing as
    /// Google Play says; not a consumable or a pending purchase. Restoring asks the same, as Google Play
    /// keeps purchases on every device.
    /// </summary>
    [Fact]
    public async Task OwnedIsWhatIsKept()
    {
        GooglePlayStore store = await Connected();
        _billing.Held =
        [
            Bought("gems_100", "g", acknowledged: true),
            Bought("no_ads", "a", orderId: "GPA.2", acknowledged: true),
            Bought("season", "s", acknowledged: true, renewing: true),
            Bought("season", "p", state: PlayCodes.Pending),
        ];

        OwnedResult owned = await store.Owned(CancellationToken.None);
        Assert.Null(owned.Failure);
        Assert.Equal(["NoAds GPA.2 False", "Season GPA.0 True"], owned.Products.Select(product => $"{product.Product.Name} {product.TransactionId} {product.Renews}"));
        Assert.Equal(Ownership.Owned, owned.Of(NoAds.Key));
        Assert.Equal(Ownership.NotOwned, owned.Of(Gems.Key));
        Assert.Equal(2, (await store.Restore(CancellationToken.None)).Products.Count);

        _billing.OwnedCode = PlayCodes.ServiceDisconnected;
        Assert.Equal(PurchaseError.NotConnected, (await store.Owned(CancellationToken.None)).Failure!.Error);
    }

    /// <summary>Purchases Google Play tells of later, a pending one paid for, arrive; those not paid for, and a failed update, do not.</summary>
    [Fact]
    public async Task PurchasesToldLaterArrive()
    {
        GooglePlayStore store = await Connected();
        store.Updated(new PlayPurchases(PlayCodes.Ok, string.Empty, [Bought("gems_100", "later"), Bought("no_ads", "waiting", state: PlayCodes.Pending)]));
        store.Updated(new PlayPurchases(PlayCodes.Error, string.Empty, [Bought("gems_100", "failed")]));
        Assert.Equal(["gems_100 later"], _arrived.Said);
    }

    private static PlayPurchase Bought(string id, string token, int state = PlayCodes.Purchased, string? orderId = "GPA.0", bool acknowledged = false, bool renewing = false, string? account = null) =>
        new([id], token, orderId, 1_700_000_000_000, state, acknowledged, renewing, account, "{}", "signature");

    /// <summary>Google Play Billing as a test scripts it: what it answers each call, and what it was asked.</summary>
    private sealed class FakeBilling : IPlayBilling
    {
        public PlayResult Connecting { get; set; } = new(PlayCodes.Ok, string.Empty);

        public List<PlayPurchase> Held { get; set; } = [];

        public int OwnedCode { get; set; } = PlayCodes.Ok;

        public List<PlayProduct> Listed { get; set; } = [];

        public int ProductsCode { get; set; } = PlayCodes.Ok;

        public PlayQuery? Asked { get; private set; }

        public PlayPurchases Bought { get; set; } = new(PlayCodes.Ok, string.Empty, []);

        public (string Id, string Type, string? BasePlan, string? Offer, string? Account) Buying { get; private set; }

        public PlayResult Finishing { get; set; } = new(PlayCodes.Ok, string.Empty);

        public (string Token, bool Consume) Finished { get; private set; }

        public Task<PlayResult> Connect() => Task.FromResult(Connecting);

        public Task<PlayProducts> Products(PlayQuery query)
        {
            Asked = query;
            return Task.FromResult(new PlayProducts(ProductsCode, string.Empty, ProductsCode == PlayCodes.Ok ? Listed : null));
        }

        public Task<PlayPurchases> Buy(string id, string type, string? basePlan, string? offer, string? account)
        {
            Buying = (id, type, basePlan, offer, account);
            return Task.FromResult(Bought);
        }

        public Task<PlayResult> Finish(string token, bool consume)
        {
            Finished = (token, consume);
            return Task.FromResult(Finishing);
        }

        public Task<PlayPurchases> Owned() => Task.FromResult(new PlayPurchases(OwnedCode, string.Empty, OwnedCode == PlayCodes.Ok ? Held : null));
    }

    /// <summary>The purchases a store told of, as "id token".</summary>
    private sealed class Arrivals : IStoreEvents
    {
        public List<string> Said { get; } = [];

        public void Arrived(StorePurchase purchase) =>
            Said.Add($"{purchase.Product.Id} {((GooglePlayPurchase)purchase).Token}");

        public void OwnershipChanged()
        {
        }
    }
}
