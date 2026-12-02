using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Purchases;

/// <summary>How the Test Store's window answers a purchase the game asked for.</summary>
internal enum TestAnswer
{
    /// <summary>Paid for.</summary>
    Buy,

    /// <summary>The player changed their mind.</summary>
    Cancel,

    /// <summary>Waiting for payment or approval, which the window gives or refuses later.</summary>
    Defer,

    /// <summary>The payment was declined.</summary>
    Decline,

    /// <summary>The store couldn't be reached.</summary>
    NotConnected,

    /// <summary>Purchases are turned off.</summary>
    NotAllowed,
}

/// <summary>Where a purchase the Test Store keeps is.</summary>
internal enum TestPurchaseState
{
    /// <summary>Waiting for payment or approval.</summary>
    Deferred,

    /// <summary>Paid for, and not finished: told to the game until it is.</summary>
    Paid,

    /// <summary>Finished: a non-consumable or subscription kept as the player's.</summary>
    Finished,
}

/// <summary>A purchase the Test Store keeps.</summary>
internal sealed class TestPurchase
{
    public required string TransactionId { get; init; }

    public required string ProductId { get; init; }

    public required ProductKind Kind { get; init; }

    public required DateTimeOffset Time { get; set; }

    public required TestPurchaseState State { get; set; }

    public Guid? Account { get; init; }
}

/// <summary>A purchase the game asked for, waiting for the window's answer.</summary>
internal sealed class TestAsk(StoreProduct product, string title, string price)
{
    public StoreProduct Product { get; } = product;

    public string Title { get; } = title;

    public string Price { get; } = price;

    // Let go of asynchronously, so the purchase goes on as the engine's posted code, not inside the
    // window's draw that answered it.
    public TaskCompletionSource<TestAnswer> Answered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// The store the game buys in while it plays in the editor: it sells Project Settings > Purchases as
/// each product's Test listing says, asks in its window how each purchase ends, and keeps what was
/// bought in the project's cache, so purchases outlive Stop and the editor, as a real store's do.
/// </summary>
/// <remarks>
/// It does what a real store does that a game must handle: a purchase deferred and approved later, one
/// left unfinished as the game stopped and told of again as it next plays, a store that can't be
/// reached, a purchase that couldn't be finished, one bought outside the game, a refund and a
/// subscription that runs out. Engine thread: its window draws there, and the game asks it there.
/// </remarks>
internal sealed class TestStore : IPurchaseStore
{
    /// <summary>Its window's path, under the package's name in the Window menu.</summary>
    internal const string WindowPath = "Test Store";

    /// <summary>Its file, in the project's cache.</summary>
    internal const string FileName = "test-store.json";

    private const string Source = "purchases";

    private static readonly PurchaseFailure Unreached =
        new(PurchaseError.NotConnected, "The Test Store is offline, as its window says.");

    private readonly Func<string?> _file;
    private readonly Func<PurchasesSettings?> _settings;
    private readonly Action _show;
    private readonly List<TestPurchase> _purchases = [];
    private readonly List<TestAsk> _asks = [];
    private string? _loaded;
    private bool _offline;
    private bool _failFinishing;
    private bool _buyWithoutAsking;
    private IStoreEvents? _events;
    private IReadOnlyList<StoreProduct> _products = [];

    /// <param name="file">Where it keeps its purchases: in the project's cache; null for nowhere, as yet.</param>
    /// <param name="settings">Project Settings > Purchases as it is now; null where it can't be read.</param>
    /// <param name="show">Shows its window, for a purchase to answer.</param>
    internal TestStore(Func<string?> file, Func<PurchasesSettings?> settings, Action show)
    {
        _file = file;
        _settings = settings;
        _show = show;
    }

    /// <inheritdoc/>
    public string Name => "Test Store";

    /// <inheritdoc/>
    public bool RunsHere => true;

    /// <summary>Whether it can't be reached: every call fails as not connected.</summary>
    internal bool Offline
    {
        get => Load()._offline;
        set => Change(() => _offline = value);
    }

    /// <summary>Whether finishing a purchase fails, so it stays unfinished and is told of again.</summary>
    internal bool FailFinishing
    {
        get => Load()._failFinishing;
        set => Change(() => _failFinishing = value);
    }

    /// <summary>Whether a purchase the game asks for is bought at once, without asking the window.</summary>
    internal bool BuyWithoutAsking
    {
        get => Load()._buyWithoutAsking;
        set => Change(() => _buyWithoutAsking = value);
    }

    /// <summary>What it keeps: deferred, paid and unfinished, and owned.</summary>
    internal IReadOnlyList<TestPurchase> Purchases => Load()._purchases;

    /// <summary>The purchase the game asked for that waits for an answer, the first asked; null for none.</summary>
    internal TestAsk? Asking => _asks.Count > 0 ? _asks[0] : null;

    /// <summary>The products it sells: those it was handed as the game plays, else Project Settings > Purchases as it is.</summary>
    internal IReadOnlyList<StoreProduct> Catalog =>
        _events is not null ? _products
        : _settings() is { } settings ? Abyss.Purchases.Purchases.CatalogOf(settings)
        : [];

    /// <inheritdoc/>
    public Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(events);
        Load();
        _products = products;
        if (_offline)
        {
            return Task.FromResult<PurchaseFailure?>(Unreached);
        }

        _events = events;
        stopping.Register(() =>
        {
            if (_events == events)
            {
                _events = null;
            }
        });

        foreach (TestPurchase unfinished in _purchases.Where(purchase => purchase.State == TestPurchaseState.Paid).ToList())
        {
            Tell(unfinished);
        }

        return Task.FromResult<PurchaseFailure?>(null);
    }

    /// <inheritdoc/>
    public Task<ProductsResult> Products(CancellationToken stopping)
    {
        if (Load()._offline)
        {
            return Task.FromResult(new ProductsResult([], Unreached));
        }

        List<ProductInfo> listed = [];
        foreach (StoreProduct product in _products)
        {
            TestListing listing = ListingOf(product);
            decimal amount = (decimal)listing.Price;
            listed.Add(new ProductInfo
            {
                Product = product.Key,
                Id = product.Id,
                Kind = product.Kind,
                Title = TitleOf(product, listing),
                Price = PriceText(amount, listing.Currency),
                Amount = amount,
                Currency = listing.Currency,
            });
        }

        return Task.FromResult(new ProductsResult(listed));
    }

    /// <inheritdoc/>
    public async Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(product);
        Load();
        if (_offline)
        {
            return Failed(Unreached);
        }

        if (_purchases.Exists(purchase => purchase.ProductId == product.Id && purchase.State == TestPurchaseState.Deferred))
        {
            return Failed(new PurchaseFailure(PurchaseError.Busy, $"{product.Key} waits for payment already, in the Test Store's window."));
        }

        bool had = product.Kind == ProductKind.Consumable
            ? _purchases.Exists(purchase => purchase.ProductId == product.Id && purchase.State == TestPurchaseState.Paid)
            : _purchases.Exists(purchase => purchase.ProductId == product.Id && purchase.State is TestPurchaseState.Paid or TestPurchaseState.Finished);
        if (had)
        {
            return Failed(new PurchaseFailure(
                PurchaseError.AlreadyOwned,
                product.Kind == ProductKind.Consumable
                    ? $"{product.Key}'s last purchase isn't finished yet."
                    : $"{product.Key} is owned already."));
        }

        TestAnswer answer = _buyWithoutAsking ? TestAnswer.Buy : await Asked(product, stopping);
        switch (answer)
        {
            case TestAnswer.Buy:
                TestPurchase bought = Add(product, TestPurchaseState.Paid, account);
                return new StoreBuy(BuyOutcome.Bought, PurchaseOf(bought, product));
            case TestAnswer.Defer:
                Add(product, TestPurchaseState.Deferred, account);
                return new StoreBuy(BuyOutcome.Deferred);
            case TestAnswer.Cancel:
                return new StoreBuy(BuyOutcome.Cancelled);
            case TestAnswer.Decline:
                return Failed(new PurchaseFailure(PurchaseError.PaymentDeclined, "The Test Store declined the payment, as its window said."));
            case TestAnswer.NotAllowed:
                return Failed(new PurchaseFailure(PurchaseError.NotAllowed, "The Test Store said purchases are turned off, as its window said."));
            default:
                return Failed(new PurchaseFailure(PurchaseError.NotConnected, "The Test Store couldn't be reached, as its window said."));
        }

        static StoreBuy Failed(PurchaseFailure failure) => new(BuyOutcome.Failed, null, failure);
    }

    /// <inheritdoc/>
    public Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        Load();
        if (_offline)
        {
            return Task.FromResult<PurchaseFailure?>(Unreached);
        }

        if (_failFinishing)
        {
            return Task.FromResult<PurchaseFailure?>(new PurchaseFailure(PurchaseError.NotConnected, "The Test Store failed to finish it, as its window says."));
        }

        if (_purchases.Find(held => held.TransactionId == purchase.TransactionId) is { State: TestPurchaseState.Paid } paid)
        {
            // A consumable is used up as it is finished, as a store forgets it; anything else is kept.
            if (paid.Kind == ProductKind.Consumable)
            {
                _purchases.Remove(paid);
            }
            else
            {
                paid.State = TestPurchaseState.Finished;
            }

            Save();
        }

        return Task.FromResult<PurchaseFailure?>(null);
    }

    /// <inheritdoc/>
    public Task<OwnedResult> Owned(CancellationToken stopping)
    {
        if (Load()._offline)
        {
            return Task.FromResult(new OwnedResult([], Unreached));
        }

        List<OwnedProduct> owned = [];
        foreach (TestPurchase purchase in _purchases.Where(purchase => purchase.Kind != ProductKind.Consumable && purchase.State is TestPurchaseState.Paid or TestPurchaseState.Finished))
        {
            if (_products.FirstOrDefault(product => product.Id == purchase.ProductId) is { } product)
            {
                owned.Add(new OwnedProduct
                {
                    Product = product.Key,
                    ProductId = product.Id,
                    Kind = product.Kind,
                    TransactionId = purchase.TransactionId,
                    Bought = purchase.Time,
                    Renews = product.Kind == ProductKind.Subscription,
                    Receipt = ReceiptOf(purchase),
                });
            }
        }

        return Task.FromResult(new OwnedResult(owned));
    }

    /// <inheritdoc/>
    public Task<OwnedResult> Restore(CancellationToken stopping)
    {
        if (Load()._offline)
        {
            return Task.FromResult(new OwnedResult([], Unreached));
        }

        foreach (TestPurchase unfinished in _purchases.Where(purchase => purchase.State == TestPurchaseState.Paid).ToList())
        {
            Tell(unfinished);
        }

        return Owned(stopping);
    }

    /// <summary>Answers the purchase the game asked for, as the window was pressed.</summary>
    internal static void Answer(TestAsk ask, TestAnswer answer) => ask.Answered.TrySetResult(answer);

    /// <summary>A deferred purchase paid for: told to the game, which grants it.</summary>
    internal void Approve(TestPurchase purchase)
    {
        if (purchase.State != TestPurchaseState.Deferred)
        {
            return;
        }

        purchase.State = TestPurchaseState.Paid;
        purchase.Time = DateTimeOffset.UtcNow;
        Save();
        Tell(purchase);
    }

    /// <summary>A deferred purchase refused: gone, never granted.</summary>
    internal void Decline(TestPurchase purchase)
    {
        if (purchase.State == TestPurchaseState.Deferred && _purchases.Remove(purchase))
        {
            Save();
        }
    }

    /// <summary>A non-consumable refunded, or a subscription run out: no longer owned, as the game is told.</summary>
    internal void TakeBack(TestPurchase purchase)
    {
        if (_purchases.Remove(purchase))
        {
            Save();
            _events?.OwnershipChanged();
        }
    }

    /// <summary>A product bought outside the game - on another device, from the store's page - paid for and told to the game.</summary>
    internal void BuyOutside(StoreProduct product)
    {
        Load();
        Tell(Add(product, TestPurchaseState.Paid, null));
    }

    /// <summary>Forgets every purchase, as a new account would have none; the game is told owning changed.</summary>
    internal void Forget()
    {
        Load();
        _purchases.Clear();
        Save();
        _events?.OwnershipChanged();
    }

    /// <summary>The title <paramref name="product"/> is sold by.</summary>
    internal string TitleOf(StoreProduct product) => TitleOf(product, ListingOf(product));

    /// <summary>The title of the product a purchase is of; its id where no product has it now.</summary>
    internal string TitleOf(TestPurchase purchase) =>
        Catalog.FirstOrDefault(product => product.Id == purchase.ProductId) is { } product ? TitleOf(product) : purchase.ProductId;

    /// <summary>What a price is written as: <c>$0.99</c>, <c>120 JPY</c>.</summary>
    internal static string PriceText(decimal amount, string currency)
    {
        // Yen and won have no smaller coin; the rest are written to the cent.
        string number = amount.ToString(currency is "JPY" or "KRW" ? "0" : "0.00", CultureInfo.InvariantCulture);
        return currency switch
        {
            "USD" => $"${number}",
            "EUR" => $"€{number}",
            "GBP" => $"£{number}",
            _ => $"{number} {currency}",
        };
    }

    private async Task<TestAnswer> Asked(StoreProduct product, CancellationToken stopping)
    {
        TestListing listing = ListingOf(product);
        var ask = new TestAsk(product, TitleOf(product, listing), PriceText((decimal)listing.Price, listing.Currency));
        _asks.Add(ask);
        _show();
        try
        {
            using CancellationTokenRegistration stopped = stopping.Register(() => ask.Answered.TrySetCanceled(stopping));
            return await ask.Answered.Task;
        }
        finally
        {
            _asks.Remove(ask);
        }
    }

    private TestPurchase Add(StoreProduct product, TestPurchaseState state, Guid? account)
    {
        var purchase = new TestPurchase
        {
            // Never one the game was told of before, though every purchase is forgotten: the game's
            // own record of what it granted outlives this store's.
            TransactionId = $"test-{Guid.NewGuid():N}"[..17],
            ProductId = product.Id,
            Kind = product.Kind,
            Time = DateTimeOffset.UtcNow,
            State = state,
            Account = account,
        };
        _purchases.Add(purchase);
        Save();
        return purchase;
    }

    /// <summary>Tells the game a paid purchase arrived, where it plays and still sells the product.</summary>
    private void Tell(TestPurchase purchase)
    {
        if (_events is { } events && _products.FirstOrDefault(product => product.Id == purchase.ProductId) is { } product)
        {
            events.Arrived(PurchaseOf(purchase, product));
        }
    }

    private static StorePurchase PurchaseOf(TestPurchase purchase, StoreProduct product) =>
        new(product, purchase.TransactionId, purchase.Time) { Receipt = ReceiptOf(purchase), Account = purchase.Account };

    // Unsigned: a server checks a real store's receipt with that store, and is told this one is a test's.
    private static string ReceiptOf(TestPurchase purchase) =>
        $"{{\"store\":\"Test Store\",\"transaction\":\"{purchase.TransactionId}\",\"product\":\"{purchase.ProductId}\"}}";

    private TestListing ListingOf(StoreProduct product) =>
        _settings()?.Products.FirstOrDefault(defined => defined.Id == product.Id)?.Test ?? new TestListing();

    private static string TitleOf(StoreProduct product, TestListing listing) =>
        listing.Title.Length > 0 ? listing.Title : product.Key.Name;

    private void Change(Action change)
    {
        Load();
        change();
        Save();
    }

    /// <summary>Reads its file once there is one to read; this, for chaining.</summary>
    private TestStore Load()
    {
        if (_loaded is not null || _file() is not { } file)
        {
            return this;
        }

        _loaded = file;
        if (!File.Exists(file))
        {
            return this;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            _offline = Flag(root, "offline");
            _failFinishing = Flag(root, "failFinishing");
            _buyWithoutAsking = Flag(root, "buyWithoutAsking");
            if (root.TryGetProperty("purchases", out JsonElement purchases) && purchases.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement held in purchases.EnumerateArray())
                {
                    if (Read(held) is { } purchase)
                    {
                        _purchases.Add(purchase);
                    }
                }
            }
        }
        catch (Exception failed) when (failed is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Warning, Source, $"The Test Store's purchases could not be read from {file}, so it starts with none: {failed.Message}");
        }

        return this;
    }

    private static bool Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement flag) && flag.ValueKind == JsonValueKind.True;

    private static TestPurchase? Read(JsonElement held)
    {
        if (held.ValueKind != JsonValueKind.Object
            || Text(held, "transaction") is not { } transaction
            || Text(held, "product") is not { } product
            || !Enum.TryParse(Text(held, "kind"), out ProductKind kind)
            || !Enum.TryParse(Text(held, "state"), out TestPurchaseState state)
            || !DateTimeOffset.TryParse(Text(held, "time"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time))
        {
            return null;
        }

        return new TestPurchase
        {
            TransactionId = transaction,
            ProductId = product,
            Kind = kind,
            Time = time,
            State = state,
            Account = Guid.TryParse(Text(held, "account"), out Guid account) ? account : null,
        };
    }

    private static string? Text(JsonElement held, string name) =>
        held.TryGetProperty(name, out JsonElement text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    private void Save()
    {
        if (_loaded is not { } file)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssTestStore", 1);
            writer.WriteBoolean("offline", _offline);
            writer.WriteBoolean("failFinishing", _failFinishing);
            writer.WriteBoolean("buyWithoutAsking", _buyWithoutAsking);
            writer.WriteStartArray("purchases");
            foreach (TestPurchase purchase in _purchases)
            {
                writer.WriteStartObject();
                writer.WriteString("transaction", purchase.TransactionId);
                writer.WriteString("product", purchase.ProductId);
                writer.WriteString("kind", purchase.Kind.ToString());
                writer.WriteString("state", purchase.State.ToString());
                writer.WriteString("time", purchase.Time.ToString("O", CultureInfo.InvariantCulture));
                if (purchase.Account is { } account)
                {
                    writer.WriteString("account", account.ToString("D"));
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Encoding.UTF8.GetString(buffer.ToArray()));
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"The Test Store's purchases could not be written to {file}: {failed.Message}");
        }
    }
}
