namespace Abyss.Purchases.Tests;

/// <summary>
/// The Purchases service against a store a test scripts: every purchase granted in one place and
/// finished only after; one the handler couldn't grant left unfinished and granted as the game next
/// starts; one told of before a handler, twice, or after it was granted but not finished, granted
/// once; owning unknown where the store can't be asked; no store, and a store not reached, said as
/// failures; a product being bought, or a consumable not yet granted, not bought again; and the
/// store asked, and the game's code run, on the engine thread.
/// </summary>
public sealed class PurchasesTests
{
    private static readonly StoreProduct Gems = new(new ProductKey("Gems100"), "gems_100", ProductKind.Consumable);
    private static readonly StoreProduct NoAds = new(new ProductKey("NoAds"), "no_ads", ProductKind.NonConsumable);
    private static readonly StoreProduct Pass = new(new ProductKey("SeasonPass"), "season_pass", ProductKind.Subscription);

    private readonly Pump _engine = new();
    private readonly FakeStore _store = new();
    private readonly Kept _kept = new();

    /// <summary>
    /// A purchase bought is handed to the handler before Buy returns - on the engine thread, the store
    /// not yet told it is finished - and finished once it is granted, which the ledger keeps.
    /// </summary>
    [Fact]
    public async Task ABoughtPurchaseIsGrantedBeforeBuyReturnsAndFinishedAfter()
    {
        Purchases purchases = Started();
        List<(Purchase Purchase, bool Finished, bool OnEngine)> granted = [];
        purchases.OnBought(purchase => granted.Add((purchase, _store.Finished.Contains(purchase.TransactionId), SynchronizationContext.Current == _engine)));
        purchases.Account = Guid.Parse("8b1ed2a0-5c55-4c43-a3c7-6c1b0e2f3d4e");

        BuyResult result = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));

        Assert.Equal((BuyOutcome.Bought, true, null), (result.Outcome, result.Granted, result.Failure));
        (Purchase purchase, bool finished, bool onEngine) = Assert.Single(granted);
        Assert.Equal((Gems.Key, "gems_100", ProductKind.Consumable, "Fake Store", "signed"), (purchase.Product, purchase.ProductId, purchase.Kind, purchase.Store, purchase.Receipt));
        Assert.Equal(purchases.Account, purchase.Account);
        Assert.Equal(result.Purchase, purchase);
        Assert.False(finished, "finished before it was granted");
        Assert.True(onEngine, "granted off the engine thread");
        Assert.Equal([purchase.TransactionId], _store.Finished);
        Assert.True(_kept.Ledger().WasGranted(purchase.TransactionId));
    }

    /// <summary>
    /// A handler that throws leaves the purchase unfinished and Buy says it wasn't granted; as the game
    /// next starts, the store tells of it again, and it is granted and finished then.
    /// </summary>
    [Fact]
    public async Task APurchaseTheHandlerCouldNotGrantComesAgainAsTheGameNextStarts()
    {
        Purchases first = Started();
        first.OnBought(_ => throw new HttpRequestException("the game's server is down"));
        BuyResult result = await _engine.Until(_engine.Within(() => first.Buy(NoAds.Key)));
        Assert.Equal((BuyOutcome.Bought, false), (result.Outcome, result.Granted));
        Assert.Empty(_store.Finished);

        Purchases second = Started();
        List<string> granted = [];
        second.OnBought(purchase => granted.Add(purchase.TransactionId));
        _engine.Drain();

        Assert.Equal([result.Purchase!.TransactionId], granted);
        Assert.Equal(granted, _store.Finished);
    }

    /// <summary>A purchase the store told of before the game gave a handler waits, unfinished, and is granted once it does.</summary>
    [Fact]
    public void APurchaseToldOfBeforeAHandlerWaitsForOne()
    {
        StorePurchase left = _store.Paid(Gems);
        _store.Unfinished.Add(left);
        Purchases purchases = Started();
        _engine.Drain();
        Assert.Empty(_store.Finished);

        List<string> granted = [];
        _engine.Within(() =>
        {
            purchases.OnBought(purchase => granted.Add(purchase.TransactionId));
            return 0;
        });
        _engine.Drain();

        Assert.Equal([left.TransactionId], granted);
        Assert.Equal([left.TransactionId], _store.Finished);
    }

    /// <summary>
    /// A purchase told of twice - by Buy and as it arrived, or twice as it arrived - is granted once;
    /// told of after it was finished, nothing is done.
    /// </summary>
    [Fact]
    public async Task APurchaseToldOfTwiceIsGrantedOnce()
    {
        Purchases purchases = Started();
        List<string> granted = [];
        purchases.OnBought(purchase => granted.Add(purchase.TransactionId));
        _store.Buying = product =>
        {
            StorePurchase paid = _store.Paid(product);
            _store.Events!.Arrived(paid);
            _store.Events!.Arrived(paid);
            return new StoreBuy(BuyOutcome.Bought, paid);
        };

        BuyResult result = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        _store.Events!.Arrived(_store.Paid(Gems) with { TransactionId = result.Purchase!.TransactionId });
        _engine.Drain();

        Assert.Equal([result.Purchase.TransactionId], granted);
        Assert.Equal([result.Purchase.TransactionId], _store.Finished);
    }

    /// <summary>
    /// A purchase told of again while its grant still waits - on the game's server - waits on that
    /// grant rather than being granted twice, and is finished once, as the grant ends.
    /// </summary>
    [Fact]
    public void APurchaseToldOfAgainWhileItsGrantWaitsIsGrantedOnce()
    {
        Purchases purchases = Started();
        var server = new TaskCompletionSource();
        int grants = 0;
        purchases.OnBought(async _ =>
        {
            grants++;
            await server.Task;
        });
        StorePurchase paid = _store.Paid(NoAds);

        _store.Events!.Arrived(paid);
        _engine.Drain();
        _store.Events!.Arrived(paid);
        _engine.Drain();
        Assert.Equal(1, grants);
        Assert.Empty(_store.Finished);

        server.SetResult();
        _engine.Drain();
        Assert.Equal(1, grants);
        Assert.Equal([paid.TransactionId], _store.Finished);
    }

    /// <summary>
    /// A purchase granted that the store couldn't finish is kept as granted: told of again as the game
    /// next starts, it is finished without being granted again.
    /// </summary>
    [Fact]
    public async Task APurchaseGrantedButNotFinishedIsFinishedLaterWithoutGrantingItAgain()
    {
        _store.FinishFails = new PurchaseFailure(PurchaseError.NotConnected, "offline");
        Purchases first = Started();
        int grants = 0;
        first.OnBought(_ => grants++);
        BuyResult result = await _engine.Until(_engine.Within(() => first.Buy(NoAds.Key)));
        Assert.Equal((true, 1), (result.Granted, grants));
        Assert.Empty(_store.Finished);

        _store.FinishFails = null;
        Purchases second = Started();
        second.OnBought(_ => grants++);
        _engine.Drain();

        Assert.Equal(1, grants);
        Assert.Equal([result.Purchase!.TransactionId], _store.Finished);
    }

    /// <summary>
    /// Owning is the store's answer each time: owned and not owned where it could be asked, unknown -
    /// never "not owned" - where it couldn't.
    /// </summary>
    [Fact]
    public async Task OwningIsUnknownWhereTheStoreCouldNotBeAsked()
    {
        Purchases purchases = Started();
        _store.Owning = new OwnedResult([new OwnedProduct
        {
            Product = NoAds.Key,
            ProductId = NoAds.Id,
            Kind = NoAds.Kind,
            TransactionId = "fake-0",
            Bought = DateTimeOffset.UtcNow,
        }]);
        Assert.Equal(Ownership.Owned, await _engine.Until(_engine.Within(() => purchases.Owns(NoAds.Key))));
        Assert.Equal(Ownership.NotOwned, await _engine.Until(_engine.Within(() => purchases.Owns(Pass.Key))));

        _store.Owning = new OwnedResult([], new PurchaseFailure(PurchaseError.NotAllowed, "signed out"));
        Assert.Equal(Ownership.Unknown, await _engine.Until(_engine.Within(() => purchases.Owns(NoAds.Key))));
    }

    /// <summary>With no store where the game runs, every call fails as no store, and owning is unknown.</summary>
    [Fact]
    public async Task WithNoStoreEveryCallSaysSo()
    {
        Purchases purchases = StartedWith(null);

        BuyResult bought = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        ProductsResult listed = await _engine.Until(_engine.Within(() => purchases.Products()));
        OwnedResult restored = await _engine.Until(_engine.Within(() => purchases.Restore()));

        Assert.Equal((BuyOutcome.Failed, PurchaseError.NoStore), (bought.Outcome, bought.Failure!.Error));
        Assert.Equal(PurchaseError.NoStore, listed.Failure!.Error);
        Assert.Equal(Ownership.Unknown, restored.Of(NoAds.Key));
        Assert.Null(purchases.Store);
    }

    /// <summary>
    /// A store not reached as the game started is tried again at each call, and so is one a call found
    /// it couldn't reach; once reached, it is not reached again.
    /// </summary>
    [Fact]
    public async Task AStoreNotReachedIsTriedAgainAtTheNextCall()
    {
        _store.Unreachable = new PurchaseFailure(PurchaseError.NotConnected, "no network");
        Purchases purchases = Started();
        purchases.OnBought(_ => { });
        BuyResult unreached = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        Assert.Equal(PurchaseError.NotConnected, unreached.Failure!.Error);
        Assert.True(unreached.Failure.CanRetry);
        Assert.Equal(2, _store.Connects);

        _store.Unreachable = null;
        Assert.Equal(BuyOutcome.Bought, (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Outcome);
        Assert.Equal(BuyOutcome.Bought, (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Outcome);
        Assert.Equal(3, _store.Connects);

        _store.Buying = _ => new StoreBuy(BuyOutcome.Failed, null, new PurchaseFailure(PurchaseError.NotConnected, "lost"));
        await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        await _engine.Until(_engine.Within(() => purchases.Products()));
        Assert.Equal(4, _store.Connects);
    }

    /// <summary>
    /// A product being bought isn't bought again meanwhile, and a consumable bought and not yet granted
    /// isn't bought again until it is.
    /// </summary>
    [Fact]
    public async Task AProductIsNotBoughtTwiceAtOnceNorAgainBeforeItIsGranted()
    {
        Purchases purchases = Started();
        _store.Held = new TaskCompletionSource<StoreBuy>();
        Task<BuyResult> first = _engine.Within(() => purchases.Buy(Gems.Key));
        _engine.Drain();
        BuyResult second = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        Assert.Equal(PurchaseError.Busy, second.Failure!.Error);

        _store.Held.SetResult(new StoreBuy(BuyOutcome.Bought, _store.Paid(Gems)));
        _store.Held = null;
        BuyResult bought = await _engine.Until(first);
        Assert.Equal((BuyOutcome.Bought, false), (bought.Outcome, bought.Granted));

        BuyResult again = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        Assert.Equal(PurchaseError.AlreadyOwned, again.Failure!.Error);
    }

    /// <summary>
    /// Asked from another thread, the store is asked and the handler run on the engine thread, as the
    /// engine's posted code.
    /// </summary>
    [Fact]
    public async Task CallsFromAnotherThreadAreAnsweredOnTheEngineThread()
    {
        Purchases purchases = Started();
        bool? onEngine = null;
        purchases.OnBought(_ => onEngine = SynchronizationContext.Current == _engine);

        Task<BuyResult> elsewhere = Task.Run(() => purchases.Buy(Gems.Key));
        BuyResult result = await _engine.Until(elsewhere);

        Assert.Equal(BuyOutcome.Bought, result.Outcome);
        Assert.True(onEngine);
    }

    /// <summary>A deferred purchase grants nothing until its payment arrives from the store, and is granted then.</summary>
    [Fact]
    public async Task ADeferredPurchaseIsGrantedWhenItsPaymentArrives()
    {
        Purchases purchases = Started();
        List<ProductKey> granted = [];
        purchases.OnBought(purchase => granted.Add(purchase.Product));
        _store.Buying = _ => new StoreBuy(BuyOutcome.Deferred);

        BuyResult deferred = await _engine.Until(_engine.Within(() => purchases.Buy(Pass.Key)));
        Assert.Equal((BuyOutcome.Deferred, null), (deferred.Outcome, deferred.Purchase));
        Assert.Empty(granted);

        _store.Events!.Arrived(_store.Paid(Pass));
        _engine.Drain();
        Assert.Equal([Pass.Key], granted);
    }

    /// <summary>Cancelled and failed purchases are said as such, and a product the list doesn't have is unknown.</summary>
    [Fact]
    public async Task CancelledFailedAndUnknownPurchasesAreSaid()
    {
        Purchases purchases = Started();
        _store.Buying = _ => new StoreBuy(BuyOutcome.Cancelled);
        Assert.Equal(BuyOutcome.Cancelled, (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Outcome);

        _store.Buying = _ => new StoreBuy(BuyOutcome.Failed, null, new PurchaseFailure(PurchaseError.PaymentDeclined, "card"));
        BuyResult declined = await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)));
        Assert.Equal((BuyOutcome.Failed, PurchaseError.PaymentDeclined, false), (declined.Outcome, declined.Failure!.Error, declined.Failure.CanRetry));

        _store.Buying = _ => throw new InvalidOperationException("broken");
        Assert.Equal(PurchaseError.Other, (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Failure!.Error);

        BuyResult unknown = await _engine.Until(_engine.Within(() => purchases.Buy(new ProductKey("Gold"))));
        Assert.Equal(PurchaseError.UnknownProduct, unknown.Failure!.Error);
    }

    /// <summary>Purchases are granted in one place: a second handler is refused.</summary>
    [Fact]
    public void OnBoughtIsGivenOnce()
    {
        Purchases purchases = Started();
        purchases.OnBought(_ => { });
        Assert.Throws<InvalidOperationException>(() => purchases.OnBought(_ => Task.CompletedTask));
    }

    /// <summary>Owning changed, as the store says, is raised on the engine thread; Restore asks the store and grants what it finds unfinished.</summary>
    [Fact]
    public async Task OwningChangedIsRaisedOnTheEngineThreadAndRestoreGrantsWhatItFinds()
    {
        Purchases purchases = Started();
        bool? onEngine = null;
        purchases.OwnershipChanged += () => onEngine = SynchronizationContext.Current == _engine;
        _store.Events!.OwnershipChanged();
        Assert.Null(onEngine);
        _engine.Drain();
        Assert.True(onEngine);

        List<string> granted = [];
        purchases.OnBought(purchase => granted.Add(purchase.TransactionId));
        _store.FinishFails = new PurchaseFailure(PurchaseError.Other, "later");
        await _engine.Until(_engine.Within(() => purchases.Buy(NoAds.Key)));
        _store.FinishFails = null;
        await _engine.Until(_engine.Within(() => purchases.Restore()));
        _engine.Drain();
        Assert.Equal(1, _store.Restores);
        Assert.Single(granted);
        Assert.Equal(granted, _store.Finished);
    }

    /// <summary>
    /// The store is picked for where the game runs - the editor's in the editor, else the first given
    /// that runs here - and none can be given once the game started.
    /// </summary>
    [Fact]
    public void TheStoreIsPickedForWhereTheGameRuns()
    {
        var purchases = new Purchases([Gems], _kept.Ledger());
        var elsewhere = new FakeStore { RunsHere = false };
        var here = new FakeStore();
        var editor = new FakeStore();
        purchases.AddStore(elsewhere);
        purchases.AddStore(here);

        Assert.Same(here, purchases.Pick(inEditor: false, editor));
        Assert.Same(editor, purchases.Pick(inEditor: true, editor));
        Assert.Null(new Purchases([], _kept.Ledger()).Pick(inEditor: false, editor));

        _engine.Within(() => purchases.Start(here, CancellationToken.None));
        Assert.Equal("Fake Store", purchases.Store);
        Assert.Throws<InvalidOperationException>(() => purchases.AddStore(new FakeStore()));
    }

    /// <summary>The products as the store sells them, in the list's order.</summary>
    [Fact]
    public async Task TheProductsAreAsTheStoreSellsThem()
    {
        Purchases purchases = Started();
        ProductsResult listed = await _engine.Until(_engine.Within(() => purchases.Products()));
        Assert.Null(listed.Failure);
        Assert.Equal(["gems_100", "no_ads", "season_pass"], listed.Products.Select(info => info.Id));
        Assert.Equal("$1.00", listed.Of(NoAds.Key)!.Price);
        Assert.Null(listed.Of(new ProductKey("Gold")));
    }

    /// <summary>
    /// A purchase hands the game what its product gives, as the settings say, its own copy; the player
    /// has a reward through any product they own that gives it, never through a consumable, and it is
    /// unknown where the store can't be asked.
    /// </summary>
    [Fact]
    public async Task APurchaseGivesItsRewardsAndAProductOwnedGivesItsRewards()
    {
        var gems = new RewardKey("Gems");
        var noAds = new RewardKey("NoAds");
        var settings = new PurchasesSettings
        {
            Products =
            [
                new ProductDefinition { Name = "Gems100", Id = "gems_100", Gives = [new RewardAmount { Reward = gems, Amount = 100 }, new RewardAmount { Reward = noAds }] },
                new ProductDefinition { Name = "NoAds", Id = "no_ads", Kind = ProductKind.NonConsumable, Gives = [new RewardAmount { Reward = noAds }] },
            ],
        };
        Purchases purchases = StartedWith(_store, Purchases.GivesOf(settings));
        List<Purchase> granted = [];
        purchases.OnBought(granted.Add);

        Purchase bought = (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Purchase!;
        Assert.Equal([(gems, 100), (noAds, 1)], bought.Gives.Select(given => (given.Reward, given.Amount)));
        Assert.Equal((100, 0), (bought.AmountOf(gems), bought.AmountOf(new RewardKey("Coins"))));
        bought.Gives[0].Amount = 5;
        Assert.Equal(100, (await _engine.Until(_engine.Within(() => purchases.Buy(Gems.Key)))).Purchase!.AmountOf(gems));
        Assert.Equal(100, settings.Products[0].Gives[0].Amount);
        Assert.Empty((await _engine.Until(_engine.Within(() => purchases.Buy(Pass.Key)))).Purchase!.Gives);

        _store.Owning = new OwnedResult([new OwnedProduct { Product = NoAds.Key, ProductId = "no_ads", Kind = ProductKind.NonConsumable, TransactionId = "fake-0", Bought = DateTimeOffset.UnixEpoch }]);
        OwnedResult owned = await _engine.Until(_engine.Within(() => purchases.Owned()));
        Assert.Equal([noAds], owned.Products.Single().Gives.Select(given => given.Reward));
        Assert.Equal((Ownership.Owned, Ownership.NotOwned), (owned.Of(noAds), owned.Of(gems)));
        Assert.Equal(Ownership.Owned, await _engine.Until(_engine.Within(() => purchases.Owns(noAds))));

        _store.Owning = new OwnedResult([]);
        Assert.Equal(Ownership.NotOwned, await _engine.Until(_engine.Within(() => purchases.Owns(noAds))));
        _store.Owning = new OwnedResult([], new PurchaseFailure(PurchaseError.Other, "the store is down"));
        Assert.Equal(Ownership.Unknown, await _engine.Until(_engine.Within(() => purchases.Owns(noAds))));
    }

    /// <summary>The service as the game starts, selling in this test's store, with this test's ledger.</summary>
    private Purchases Started() => StartedWith(_store);

    /// <summary>The service as the game starts, selling in <paramref name="store"/>, or nowhere, its products giving what <paramref name="gives"/> says.</summary>
    private Purchases StartedWith(IPurchaseStore? store, IReadOnlyDictionary<ProductKey, IReadOnlyList<RewardAmount>>? gives = null)
    {
        var purchases = new Purchases([Gems, NoAds, Pass], _kept.Ledger(), gives);
        _engine.Within(() => purchases.Start(store, CancellationToken.None));
        _engine.Drain();
        return purchases;
    }
}
