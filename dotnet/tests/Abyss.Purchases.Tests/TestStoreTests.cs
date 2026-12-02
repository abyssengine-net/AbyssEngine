namespace Abyss.Purchases.Tests;

/// <summary>
/// The editor's Test Store: a purchase asked in its window and answered there, each answer ending it
/// as it says; what it keeps outliving it, a purchase left unfinished told of as the game next plays;
/// a deferred purchase approved or declined; offline, failing to finish; a consumable used up as it is
/// finished and a non-consumable kept; refunds, purchases outside the game, forgetting; prices; and the
/// window drawing it all and answering.
/// </summary>
public sealed class TestStoreTests : IDisposable
{
    private static readonly StoreProduct Gems = new(new ProductKey("Gems100"), "gems_100", ProductKind.Consumable);
    private static readonly StoreProduct NoAds = new(new ProductKey("NoAds"), "no_ads", ProductKind.NonConsumable);
    private static readonly StoreProduct Pass = new(new ProductKey("SeasonPass"), "season_pass", ProductKind.Subscription);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-test-store-{Guid.NewGuid():N}");
    private readonly PurchasesSettings _settings = new()
    {
        Products =
        [
            new ProductDefinition { Name = "Gems100", Id = "gems_100", Test = new TestListing { Title = "100 Gems", Price = 1.99, Currency = "EUR" } },
            new ProductDefinition { Name = "NoAds", Id = "no_ads", Kind = ProductKind.NonConsumable },
            new ProductDefinition { Name = "SeasonPass", Id = "season_pass", Kind = ProductKind.Subscription },
        ],
    };

    private int _shown;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string File => Path.Combine(_folder, "cache", TestStore.FileName);

    /// <summary>
    /// A purchase waits for the window's answer, the window shown for it; bought, it is kept in the
    /// project's cache, unfinished, and a store reading that file tells of it as the game next plays.
    /// </summary>
    [Fact]
    public async Task APurchaseIsAnsweredInTheWindowAndOutlivesTheStore()
    {
        TestStore store = Store();
        var events = new Told();
        await store.Connect([Gems, NoAds, Pass], events, CancellationToken.None);

        Task<StoreBuy> buying = store.Buy(NoAds, account: null, CancellationToken.None);
        Assert.False(buying.IsCompleted);
        Assert.Equal(1, _shown);
        TestAsk asking = store.Asking!;
        Assert.Equal(("NoAds", "$0.99"), (asking.Title, asking.Price));

        TestStore.Answer(asking, TestAnswer.Buy);
        StoreBuy bought = await buying;
        Assert.Equal(BuyOutcome.Bought, bought.Outcome);
        Assert.Null(store.Asking);
        Assert.True(System.IO.File.Exists(File));

        TestStore next = Store();
        var told = new Told();
        await next.Connect([Gems, NoAds, Pass], told, CancellationToken.None);
        Assert.Equal([bought.Purchase!.TransactionId], told.Arrived.Select(purchase => purchase.TransactionId));
        Assert.Equal(NoAds, told.Arrived[0].Product);
    }

    /// <summary>Each of the window's answers ends a purchase as it says.</summary>
    [Theory]
    [InlineData(nameof(TestAnswer.Cancel), BuyOutcome.Cancelled, null)]
    [InlineData(nameof(TestAnswer.Defer), BuyOutcome.Deferred, null)]
    [InlineData(nameof(TestAnswer.Decline), BuyOutcome.Failed, PurchaseError.PaymentDeclined)]
    [InlineData(nameof(TestAnswer.NotConnected), BuyOutcome.Failed, PurchaseError.NotConnected)]
    [InlineData(nameof(TestAnswer.NotAllowed), BuyOutcome.Failed, PurchaseError.NotAllowed)]
    public async Task EachAnswerEndsThePurchaseAsItSays(string answered, BuyOutcome outcome, PurchaseError? error)
    {
        TestAnswer answer = Enum.Parse<TestAnswer>(answered);
        TestStore store = Store();
        await store.Connect([Gems], new Told(), CancellationToken.None);
        Task<StoreBuy> buying = store.Buy(Gems, null, CancellationToken.None);
        TestStore.Answer(store.Asking!, answer);
        StoreBuy ended = await buying;

        Assert.Equal((outcome, error), (ended.Outcome, ended.Failure?.Error));
        Assert.Null(ended.Purchase);
        Assert.Equal(answer == TestAnswer.Defer ? 1 : 0, store.Purchases.Count);
    }

    /// <summary>
    /// A deferred purchase isn't bought again while it waits; approved, it is told to the game, and
    /// declined, it is gone.
    /// </summary>
    [Fact]
    public async Task ADeferredPurchaseIsToldOnceApprovedAndGoneOnceDeclined()
    {
        TestStore store = Store();
        store.BuyWithoutAsking = false;
        var told = new Told();
        await store.Connect([Gems, Pass], told, CancellationToken.None);
        Task<StoreBuy> buying = store.Buy(Pass, null, CancellationToken.None);
        TestStore.Answer(store.Asking!, TestAnswer.Defer);
        await buying;

        store.BuyWithoutAsking = true;
        Assert.Equal(PurchaseError.Busy, (await store.Buy(Pass, null, CancellationToken.None)).Failure!.Error);
        store.Approve(store.Purchases[0]);
        Assert.Equal([Pass], told.Arrived.Select(purchase => purchase.Product));
        Assert.Equal(TestPurchaseState.Paid, store.Purchases[0].State);

        Task<StoreBuy> again = store.Buy(Gems, null, CancellationToken.None);
        StoreBuy gems = await again;
        Assert.Equal(BuyOutcome.Bought, gems.Outcome);

        store.BuyWithoutAsking = false;
        Assert.Equal(PurchaseError.AlreadyOwned, (await store.Buy(Pass, null, CancellationToken.None)).Failure!.Error);
        Task<StoreBuy> declining = store.Buy(NoAds, null, CancellationToken.None);
        TestStore.Answer(store.Asking!, TestAnswer.Defer);
        await declining;
        TestPurchase waiting = store.Purchases.Single(purchase => purchase.State == TestPurchaseState.Deferred);
        store.Decline(waiting);
        Assert.DoesNotContain(waiting, store.Purchases);
        Assert.Equal(2, store.Purchases.Count);
        Assert.Single(told.Arrived);
        Assert.Equal(0, told.Changed);
    }

    /// <summary>Offline, every call fails as not connected; failing to finish leaves a purchase unfinished.</summary>
    [Fact]
    public async Task OfflineEveryCallFailsAndFailingToFinishLeavesItUnfinished()
    {
        TestStore store = Store();
        store.Offline = true;
        Assert.Equal(PurchaseError.NotConnected, (await store.Connect([Gems], new Told(), CancellationToken.None))!.Error);
        Assert.Equal(PurchaseError.NotConnected, (await store.Buy(Gems, null, CancellationToken.None)).Failure!.Error);
        Assert.Equal(PurchaseError.NotConnected, (await store.Products(CancellationToken.None)).Failure!.Error);
        Assert.False((await store.Owned(CancellationToken.None)).Known);
        Assert.True(Store().Offline);

        store.Offline = false;
        store.BuyWithoutAsking = true;
        store.FailFinishing = true;
        await store.Connect([Gems], new Told(), CancellationToken.None);
        StoreBuy bought = await store.Buy(Gems, null, CancellationToken.None);
        Assert.Equal(PurchaseError.NotConnected, (await store.Finish(bought.Purchase!, CancellationToken.None))!.Error);
        Assert.Equal(TestPurchaseState.Paid, Assert.Single(store.Purchases).State);
        Assert.Equal(PurchaseError.AlreadyOwned, (await store.Buy(Gems, null, CancellationToken.None)).Failure!.Error);
    }

    /// <summary>
    /// A consumable finished is used up and can be bought again; a non-consumable finished is owned and
    /// can't; a subscription that runs out and a refund are no longer owned, and the game is told.
    /// </summary>
    [Fact]
    public async Task AConsumableIsUsedUpAndANonConsumableKeptUntilItIsRefunded()
    {
        TestStore store = Store();
        store.BuyWithoutAsking = true;
        var told = new Told();
        await store.Connect([Gems, NoAds, Pass], told, CancellationToken.None);

        StoreBuy gems = await store.Buy(Gems, null, CancellationToken.None);
        Assert.Null(await store.Finish(gems.Purchase!, CancellationToken.None));
        Assert.Empty(store.Purchases);
        Assert.Equal(BuyOutcome.Bought, (await store.Buy(Gems, null, CancellationToken.None)).Outcome);

        StoreBuy noAds = await store.Buy(NoAds, null, CancellationToken.None);
        await store.Finish(noAds.Purchase!, CancellationToken.None);
        StoreBuy pass = await store.Buy(Pass, null, CancellationToken.None);
        Assert.Equal(PurchaseError.AlreadyOwned, (await store.Buy(NoAds, null, CancellationToken.None)).Failure!.Error);

        OwnedResult owned = await store.Owned(CancellationToken.None);
        Assert.Equal([NoAds.Key, Pass.Key], owned.Products.Select(product => product.Product));
        Assert.Equal([false, true], owned.Products.Select(product => product.Renews));
        Assert.Equal(Ownership.NotOwned, owned.Of(Gems.Key));

        store.TakeBack(store.Purchases.First(purchase => purchase.TransactionId == pass.Purchase!.TransactionId));
        Assert.Equal(1, told.Changed);
        Assert.Equal(Ownership.NotOwned, (await store.Owned(CancellationToken.None)).Of(Pass.Key));
        Assert.Equal(Ownership.Owned, (await store.Owned(CancellationToken.None)).Of(NoAds.Key));
    }

    /// <summary>
    /// A product bought outside the game is told to the game as it plays, and as it next plays where it
    /// doesn't; Restore tells of what is unfinished; forgetting leaves nothing owned, and says so.
    /// </summary>
    [Fact]
    public async Task APurchaseOutsideTheGameIsToldAndForgettingLeavesNothing()
    {
        TestStore store = Store();
        store.BuyOutside(NoAds);
        Assert.Equal(TestPurchaseState.Paid, Assert.Single(store.Purchases).State);

        var told = new Told();
        await store.Connect([Gems, NoAds], told, CancellationToken.None);
        Assert.Single(told.Arrived);
        store.BuyOutside(Gems);
        Assert.Equal(2, told.Arrived.Count);
        await store.Restore(CancellationToken.None);
        Assert.Equal(4, told.Arrived.Count);

        store.Forget();
        Assert.Empty(store.Purchases);
        Assert.Empty((await store.Owned(CancellationToken.None)).Products);
        Assert.Equal(1, told.Changed);
    }

    /// <summary>A purchase waiting for an answer as the game stops is let go of, and the store tells the stopped game nothing more.</summary>
    [Fact]
    public async Task StoppingLetsGoOfAPurchaseWaitingForAnAnswer()
    {
        TestStore store = Store();
        using var stopping = new CancellationTokenSource();
        var told = new Told();
        await store.Connect([NoAds], told, stopping.Token);
        Task<StoreBuy> buying = store.Buy(NoAds, null, stopping.Token);

        stopping.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => buying);
        Assert.Null(store.Asking);
        store.BuyOutside(NoAds);
        Assert.Empty(told.Arrived);
    }

    /// <summary>Products are listed with their Test listing's title and price, the title their name where it has none.</summary>
    [Fact]
    public async Task ProductsAreListedAsTheirTestListingSays()
    {
        TestStore store = Store();
        await store.Connect([Gems, NoAds], new Told(), CancellationToken.None);
        ProductsResult listed = await store.Products(CancellationToken.None);

        Assert.Equal(
            [("100 Gems", "€1.99", 1.99m, "EUR"), ("NoAds", "$0.99", 0.99m, "USD")],
            listed.Products.Select(info => (info.Title, info.Price, info.Amount, info.Currency)));
        Assert.Equal("120 JPY", TestStore.PriceText(120m, "JPY"));
        Assert.Equal("£5.00", TestStore.PriceText(5m, "GBP"));
        Assert.Equal("3.50 RUB", TestStore.PriceText(3.5m, "RUB"));
    }

    /// <summary>
    /// The window shows the purchase asked for and answers it as its button is pressed; it lists what
    /// waits for payment, what isn't finished and what is owned, with buttons that act on each.
    /// </summary>
    [Fact]
    public async Task TheWindowAnswersAndActsOnWhatItLists()
    {
        TestStore store = Store();
        var told = new Told();
        await store.Connect([Gems, NoAds, Pass], told, CancellationToken.None);

        // The purchase goes on as the engine's posted code, after the draw that answered it.
        var engine = new Pump();
        Task<StoreBuy> buying = engine.Within(() => store.Buy(Gems, null, CancellationToken.None));
        var ui = new Pressing("Buy");
        TestStoreWindow.Draw(ui, store);
        Assert.Contains("heading Buying 100 Gems", ui.Said);
        Assert.Contains("label gems_100, €1.99", ui.Said);
        Assert.False(buying.IsCompleted);
        Assert.Equal(BuyOutcome.Bought, (await engine.Until(buying)).Outcome);

        store.BuyWithoutAsking = true;
        await store.Buy(NoAds, null, CancellationToken.None);
        await store.Buy(Pass, null, CancellationToken.None);
        store.TakeBack(store.Purchases.Last());
        store.BuyWithoutAsking = false;
        Task<StoreBuy> deferred = engine.Within(() => store.Buy(Pass, null, CancellationToken.None));
        TestStore.Answer(store.Asking!, TestAnswer.Defer);
        await engine.Until(deferred);

        var looking = new Pressing();
        TestStoreWindow.Draw(looking, store);
        Assert.Equal(
            ["heading Waiting for Payment", "heading Not Finished", "heading Owned", "heading Bought Outside the Game"],
            looking.Said.Where(said => said.StartsWith("heading", StringComparison.Ordinal)));
        Assert.Contains(looking.Said, said => said.StartsWith("row SeasonPass (test-", StringComparison.Ordinal) && said.EndsWith(" Info 0", StringComparison.Ordinal));
        Assert.Contains("button Forget Every Purchase", looking.Said);

        TestPurchase waiting = store.Purchases.Single(purchase => purchase.State == TestPurchaseState.Deferred);
        TestStoreWindow.Draw(new Pressing($"Approve##{waiting.TransactionId}"), store);
        Assert.Equal(TestPurchaseState.Paid, waiting.State);
        Assert.Contains(told.Arrived, purchase => purchase.TransactionId == waiting.TransactionId);

        TestStoreWindow.Draw(new Pressing("100 Gems##outside gems_100"), store);
        Assert.Equal(2, store.Purchases.Count(purchase => purchase.ProductId == "gems_100"));

        TestStoreWindow.Draw(new Pressing("Offline"), store);
        Assert.True(store.Offline);
        TestStoreWindow.Draw(new Pressing("Forget Every Purchase"), store);
        Assert.Empty(store.Purchases);
    }

    /// <summary>
    /// A non-consumable bought and not finished is listed both under Not Finished and under Owned, each
    /// row its own: no field, button or row of the window shares another's label, which is its identity.
    /// </summary>
    [Fact]
    public async Task EachRowOfTheWindowIsItsOwnWhereAPurchaseIsListedTwice()
    {
        TestStore store = Store();
        store.BuyWithoutAsking = true;
        await store.Connect([Gems, NoAds, Pass], new Told(), CancellationToken.None);
        await store.Buy(NoAds, null, CancellationToken.None);

        var looking = new Pressing();
        TestStoreWindow.Draw(looking, store);
        Assert.Equal(2, looking.Said.Count(said => said.StartsWith("row NoAds (test-", StringComparison.Ordinal)));
        Assert.Distinct(looking.Ids);
    }

    private TestStore Store() => new(() => File, () => _settings, () => _shown++);

    /// <summary>What a store told the game of.</summary>
    private sealed class Told : IStoreEvents
    {
        public List<StorePurchase> Arrived { get; } = [];

        public int Changed { get; private set; }

        void IStoreEvents.Arrived(StorePurchase purchase) => Arrived.Add(purchase);

        void IStoreEvents.OwnershipChanged() => Changed++;
    }
}
