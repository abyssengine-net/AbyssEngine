using Abyss.Purchases.AppStore;

namespace Abyss.Purchases.Tests;

/// <summary>
/// The App Store's store against a stand-in for StoreKit 2 answering as the package's Swift does: its
/// failures said as Purchases' own; the transactions paid for and not finished told as it connects and
/// as they arrive later, a renewal, a refund and a revoked share as a change of what is owned; products
/// in the order of Project Settings, at their decimal prices; a purchase waiting for approval deferred;
/// a purchase finished by its transaction's id; and what is owned, without consumables or what Apple
/// took back, a family member's share with it.
/// </summary>
public sealed class AppStoreStoreTests
{
    private static readonly StoreProduct Gems = new(new ProductKey("Gems100"), "gems_100", ProductKind.Consumable);
    private static readonly StoreProduct NoAds = new(new ProductKey("NoAds"), "no_ads", ProductKind.NonConsumable);
    private static readonly StoreProduct Season = new(new ProductKey("Season"), "season_pass", ProductKind.Subscription);

    private readonly FakeStoreKit _kit = new();
    private readonly Events _events = new();

    private AppStoreStore Store() => new(_kit, runsHere: true);

    private async Task<AppStoreStore> Connected()
    {
        AppStoreStore store = Store();
        Assert.Null(await store.Connect([Gems, NoAds, Season], _events, CancellationToken.None));
        return store;
    }

    /// <summary>Each kind of StoreKit failure is the failure Purchases knows, with StoreKit's words; none is none.</summary>
    [Fact]
    public void StoreKitFailuresArePurchasesFailures()
    {
        Assert.Null(AppStoreStore.Failure(null));
        Assert.Equal(PurchaseError.NotConnected, AppStoreStore.Failure(new(AppStoreKinds.NotConnected, string.Empty))!.Error);
        Assert.True(AppStoreStore.Failure(new(AppStoreKinds.NotConnected, string.Empty))!.CanRetry);
        Assert.Equal(PurchaseError.NotAllowed, AppStoreStore.Failure(new(AppStoreKinds.NotAllowed, string.Empty))!.Error);
        Assert.Equal(PurchaseError.UnknownProduct, AppStoreStore.Failure(new(AppStoreKinds.UnknownProduct, string.Empty))!.Error);
        Assert.Equal(PurchaseError.Cancelled, AppStoreStore.Failure(new(AppStoreKinds.Cancelled, string.Empty))!.Error);
        Assert.Equal(PurchaseError.Unverified, AppStoreStore.Failure(new(AppStoreKinds.Unverified, string.Empty))!.Error);
        PurchaseFailure other = AppStoreStore.Failure(new(AppStoreKinds.Other, "Unable to Complete Request"))!;
        Assert.Equal((PurchaseError.Other, "The App Store failed: Unable to Complete Request"), (other.Error, other.Message));
        Assert.Equal("The App Store could not be reached", AppStoreStore.Failure(new(AppStoreKinds.NotConnected, string.Empty))!.Message);
    }

    /// <summary>
    /// Connected, it tells each transaction left unfinished as one that arrived, by its id, its JWS its
    /// receipt and its account token its account; a renewal or a refunded one as a change of what is
    /// owned; not one of a product the game does not sell. A failure to connect is said.
    /// </summary>
    [Fact]
    public async Task ConnectingTellsWhatWasLeftUnfinished()
    {
        var account = Guid.NewGuid();
        _kit.Unfinished =
        [
            Transaction("gems_100", "1", account: account.ToString("D")),
            Transaction("no_ads", "2"),
            Transaction("season_pass", "3", renewal: true),
            Transaction("no_ads", "4", revoked: true),
            Transaction("unknown", "5"),
        ];
        await Connected();
        Assert.Equal(["gems_100 1 jws-1", "no_ads 2 jws-2"], _events.Arrived);
        Assert.Equal(2, _events.Changes);
        Assert.Equal(account, _events.Purchases[0].Account);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000), _events.Purchases[0].Time);

        _kit.Failing = new AppStoreFailure(AppStoreKinds.NotConnected, "The Internet connection appears to be offline.");
        PurchaseFailure? failed = await Store().Connect([Gems], _events, CancellationToken.None);
        Assert.Equal(PurchaseError.NotConnected, failed!.Error);
        Assert.EndsWith("appears to be offline.", failed.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Products are asked for by their ids in one call and listed in the order the game lists them, at
    /// their prices as the App Store shows them and as decimals; one the App Store does not sell left
    /// out, and a failure said.
    /// </summary>
    [Fact]
    public async Task ProductsAreListedAtTheirPrices()
    {
        AppStoreStore store = await Connected();
        _kit.Listed =
        [
            new AppStoreListed("season_pass", "Season Pass", "Every level", "$4.99", "4.99", "USD"),
            new AppStoreListed("gems_100", "100 Gems", "A pile", "1,99 €", "1.99", "EUR"),
        ];

        ProductsResult listed = await store.Products(CancellationToken.None);
        Assert.Null(listed.Failure);
        Assert.Equal(["gems_100", "no_ads", "season_pass"], _kit.Asked);
        Assert.Equal(["Gems100", "Season"], listed.Products.Select(product => product.Product.Name));
        ProductInfo gems = listed.Of(Gems.Key)!;
        Assert.Equal(("100 Gems", "A pile", "1,99 €", 1.99m, "EUR"), (gems.Title, gems.Description, gems.Price, gems.Amount, gems.Currency));
        Assert.Equal(4.99m, listed.Of(Season.Key)!.Amount);

        _kit.Failing = new AppStoreFailure(AppStoreKinds.NotConnected, string.Empty);
        Assert.Equal(PurchaseError.NotConnected, (await store.Products(CancellationToken.None)).Failure!.Error);
    }

    /// <summary>
    /// A purchase paid for is bought, by its transaction's id, its JWS its receipt, for the account's
    /// UUID asked; one waiting for approval deferred; one the player canceled canceled; an unverified one
    /// and one of a product not sold failures; and one ended with no transaction a failure.
    /// </summary>
    [Fact]
    public async Task BuyingEndsAsStoreKitSays()
    {
        AppStoreStore store = await Connected();
        var account = Guid.NewGuid();
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Bought, Transaction("gems_100", "10", account: account.ToString("D")), null);
        StoreBuy bought = await store.Buy(Gems, account, CancellationToken.None);
        Assert.Equal(BuyOutcome.Bought, bought.Outcome);
        Assert.Equal(("10", "jws-10", account), (bought.Purchase!.TransactionId, bought.Purchase.Receipt, bought.Purchase.Account));
        Assert.Equal(("gems_100", account.ToString("D")), _kit.Bought);

        _kit.Buying = new AppStoreBuying(AppStoreKinds.Pending, null, null);
        Assert.Equal(BuyOutcome.Deferred, (await store.Buy(NoAds, null, CancellationToken.None)).Outcome);
        Assert.Equal(("no_ads", (string?)null), _kit.Bought);
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Cancelled, null, null);
        Assert.Equal(BuyOutcome.Cancelled, (await store.Buy(Gems, null, CancellationToken.None)).Outcome);
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Failed, null, new AppStoreFailure(AppStoreKinds.Unverified, "invalid signature"));
        StoreBuy unverified = await store.Buy(Gems, null, CancellationToken.None);
        Assert.Equal((BuyOutcome.Failed, PurchaseError.Unverified), (unverified.Outcome, unverified.Failure!.Error));
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Failed, null, new AppStoreFailure(AppStoreKinds.UnknownProduct, "no product season_pass"));
        Assert.Equal(PurchaseError.UnknownProduct, (await store.Buy(Season, null, CancellationToken.None)).Failure!.Error);
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Bought, null, null);
        Assert.Equal(PurchaseError.Other, (await store.Buy(Gems, null, CancellationToken.None)).Failure!.Error);
    }

    /// <summary>A purchase is finished by its transaction's id; a failure said as Purchases' own; one not bought in the App Store refused.</summary>
    [Fact]
    public async Task FinishingIsByTheTransactionsId()
    {
        AppStoreStore store = await Connected();
        _kit.Buying = new AppStoreBuying(AppStoreKinds.Bought, Transaction("no_ads", "20"), null);
        StorePurchase noAds = (await store.Buy(NoAds, null, CancellationToken.None)).Purchase!;
        Assert.Null(await store.Finish(noAds, CancellationToken.None));
        Assert.Equal("20", _kit.Finished);

        _kit.Finishing = new AppStoreFailure(AppStoreKinds.Other, "no unfinished transaction 20");
        Assert.Equal(PurchaseError.Other, (await store.Finish(noAds, CancellationToken.None))!.Error);
        Assert.Equal(PurchaseError.Other, (await store.Finish(new StorePurchase(Gems, "elsewhere", DateTimeOffset.UnixEpoch), CancellationToken.None))!.Error);
    }

    /// <summary>
    /// What is owned is each non-consumable and subscription the player is entitled to, a family
    /// member's share with it, a subscription with when it runs out and whether it renews; not a
    /// consumable, nor one Apple took back. Restoring answers the same, after asking the App Store, and
    /// a player who canceled the sign-in is told so.
    /// </summary>
    [Fact]
    public async Task OwnedIsWhatThePlayerIsEntitledTo()
    {
        AppStoreStore store = await Connected();
        _kit.Entitled =
        [
            Transaction("gems_100", "30"),
            Transaction("no_ads", "31", shared: true),
            Transaction("season_pass", "32", expires: 1_800_000_000_000, renews: true),
            Transaction("no_ads", "33", revoked: true),
        ];

        OwnedResult owned = await store.Owned(CancellationToken.None);
        Assert.Null(owned.Failure);
        Assert.Equal(["NoAds 31 False", "Season 32 True"], owned.Products.Select(product => $"{product.Product.Name} {product.TransactionId} {product.Renews}"));
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000), owned.Products[1].Expires);
        Assert.Null(owned.Products[0].Expires);
        Assert.Equal("jws-32", owned.Products[1].Receipt);
        Assert.Equal(Ownership.Owned, owned.Of(NoAds.Key));
        Assert.Equal(Ownership.NotOwned, owned.Of(Gems.Key));

        Assert.Equal(2, (await store.Restore(CancellationToken.None)).Products.Count);
        Assert.True(_kit.Restored);
        _kit.Failing = new AppStoreFailure(AppStoreKinds.Cancelled, "The user canceled the sign-in.");
        OwnedResult refused = await store.Restore(CancellationToken.None);
        Assert.Equal((PurchaseError.Cancelled, Ownership.Unknown), (refused.Failure!.Error, refused.Of(NoAds.Key)));
    }

    /// <summary>
    /// Transactions StoreKit tells of later arrive: a purchase made outside the game, one approved after
    /// Ask to Buy. A renewal and a refund change what is owned instead; one of a product the game does
    /// not sell is passed over.
    /// </summary>
    [Fact]
    public async Task TransactionsToldLaterArrive()
    {
        AppStoreStore store = await Connected();
        store.Updated(Transaction("gems_100", "40"));
        store.Updated(Transaction("season_pass", "41", renewal: true));
        store.Updated(Transaction("no_ads", "42", revoked: true));
        store.Updated(Transaction("unknown", "43"));
        Assert.Equal(["gems_100 40 jws-40"], _events.Arrived);
        Assert.Equal(2, _events.Changes);
    }

    private static AppStoreTransaction Transaction(string product, string id, string? account = null, bool shared = false, long? expires = null, bool renews = false, bool revoked = false, bool renewal = false) =>
        new(id, product, 1_700_000_000_000, "jws-" + id, account, shared, expires, renews, revoked, renewal);

    /// <summary>StoreKit 2 as a test scripts it: what it answers each call, and what it was asked.</summary>
    private sealed class FakeStoreKit : IStoreKit
    {
        public AppStoreFailure? Failing { get; set; }

        public List<AppStoreTransaction> Unfinished { get; set; } = [];

        public List<AppStoreTransaction> Entitled { get; set; } = [];

        public List<AppStoreListed> Listed { get; set; } = [];

        public List<string>? Asked { get; private set; }

        public AppStoreBuying Buying { get; set; } = new(AppStoreKinds.Cancelled, null, null);

        public (string Id, string? Account) Bought { get; private set; }

        public AppStoreFailure? Finishing { get; set; }

        public string? Finished { get; private set; }

        public bool Restored { get; private set; }

        public Task<AppStoreTransactions> Connect() => Task.FromResult(new AppStoreTransactions(Failing is null ? Unfinished : [], Failing));

        public Task<AppStoreProducts> Products(List<string> ids)
        {
            Asked = ids;
            return Task.FromResult(new AppStoreProducts(Failing is null ? Listed : [], Failing));
        }

        public Task<AppStoreBuying> Buy(string id, string? account)
        {
            Bought = (id, account);
            return Task.FromResult(Buying);
        }

        public Task<AppStoreFinished> Finish(string id)
        {
            Finished = id;
            return Task.FromResult(new AppStoreFinished(Finishing));
        }

        public Task<AppStoreTransactions> Owned() => Task.FromResult(new AppStoreTransactions(Failing is null ? Entitled : [], Failing));

        public Task<AppStoreTransactions> Restore()
        {
            Restored = true;
            return Owned();
        }
    }

    /// <summary>What a store told: purchases that arrived, as "id transaction receipt", and changes of what is owned.</summary>
    private sealed class Events : IStoreEvents
    {
        public List<string> Arrived { get; } = [];

        public List<StorePurchase> Purchases { get; } = [];

        public int Changes { get; private set; }

        void IStoreEvents.Arrived(StorePurchase purchase)
        {
            Arrived.Add($"{purchase.Product.Id} {purchase.TransactionId} {purchase.Receipt}");
            Purchases.Add(purchase);
        }

        public void OwnershipChanged() => Changes++;
    }
}
