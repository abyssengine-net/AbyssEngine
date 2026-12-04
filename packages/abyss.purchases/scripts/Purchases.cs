using Abyss.Core;

namespace Abyss.Purchases;

/// <summary>
/// The game's purchases, a world service: what the store sells and at what price, buying, granting
/// what was bought, what the player owns, and restoring it. Got with
/// <c>world.Services.Get&lt;Purchases&gt;()</c>, where the Purchases package is in the game.
/// </summary>
/// <remarks>
/// <para>
/// <b>Granting.</b> Every purchase is granted in one place, the handler given to
/// <see cref="OnBought(Action{Purchase})"/> as the game's plugin builds: one bought now, one left
/// unfinished as the game last ran, one whose payment came through later, one bought outside the
/// game. Once the handler returns, the purchase is finished with the store; where it throws, the
/// purchase stays unfinished and comes to it again, at the latest when the game next starts. A
/// purchase is never finished before it is granted, and never granted twice on one device.
/// </para>
/// <para>
/// <b>Asking.</b> Nothing waits for the store to be reached first: each call reaches it as it needs
/// to and says how that went, a failure included, rather than throwing. The store is picked as the
/// game starts: the Test Store in the editor, else the one a store's package added for where the
/// game runs. Where none sells, every call fails as <see cref="PurchaseError.NoStore"/>.
/// </para>
/// <para>
/// <b>Owning</b> is asked of the store each time: a non-consumable or a subscription may be refunded,
/// run out or bought on another device, so the game asks <see cref="Owns"/> as it starts rather than
/// keeping it in a save. Where the store can't be asked, the answer is
/// <see cref="Ownership.Unknown"/>, never "not owned".
/// </para>
/// <para>
/// Its calls can be made from any code of the game's; the store is asked, and the handler and
/// <see cref="OwnershipChanged"/> run, on the engine thread between frames, as a flow's code does.
/// What it is waiting on as the game stops is let go of.
/// </para>
/// </remarks>
public sealed class Purchases
{
    private const string Source = "purchases";

    private static readonly PurchaseFailure NoStoreHere =
        new(PurchaseError.NoStore, "Nothing sells where the game runs: no store's package in the game is for this platform.");

    private readonly IReadOnlyList<StoreProduct> _catalog;
    private readonly IReadOnlyDictionary<ProductKey, IReadOnlyList<RewardAmount>> _gives;
    private readonly PurchaseLedger _ledger;
    private readonly List<IPurchaseStore> _stores = [];
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Events _events;

    // Purchases the store told of before the game gave a handler, granted once it does.
    private readonly List<StorePurchase> _waiting = [];

    // Purchases being granted and finished, by their transactions: told of twice at once, granted once.
    private readonly Dictionary<string, (StoreProduct Product, Task<bool> Granting)> _delivering = new(StringComparer.Ordinal);

    // Finished as the game runs, whatever the ledger kept: told of again, nothing is done.
    private readonly HashSet<string> _finishedNow = new(StringComparer.Ordinal);

    private readonly HashSet<ProductKey> _buying = [];
    private SynchronizationContext? _engine;
    private CancellationToken _stopping;
    private IPurchaseStore? _store;
    private bool _connected;
    private Task<PurchaseFailure?>? _connecting;
    private Func<Purchase, Task>? _grant;
    private bool _saidUngranted;

    /// <param name="catalog">The products, as Project Settings > Purchases lists them.</param>
    /// <param name="ledger">What the game granted on this device.</param>
    /// <param name="gives">What each product gives, as Project Settings > Purchases says; none where it is not given.</param>
    internal Purchases(IReadOnlyList<StoreProduct> catalog, PurchaseLedger ledger, IReadOnlyDictionary<ProductKey, IReadOnlyList<RewardAmount>>? gives = null)
    {
        _catalog = catalog;
        _gives = gives ?? new Dictionary<ProductKey, IReadOnlyList<RewardAmount>>();
        _ledger = ledger;
        _events = new Events(this);
    }

    /// <summary>
    /// The store purchases are made in, from the game's start - its plugins' BeforeFirstScene - on:
    /// <c>Test Store</c> in the editor; null where none sells.
    /// </summary>
    public string? Store => _store?.Name;

    /// <summary>
    /// The player's account purchases are tied to from now on: an id of the game's own for the
    /// player, with nothing personal in it, which the store keeps with each purchase and gives back,
    /// so the game's server can tell whose a purchase is. Null for none.
    /// </summary>
    public Guid? Account { get; set; }

    /// <summary>
    /// Raised on the engine thread as the store says what the player owns changed outside a purchase:
    /// a refund, a subscription run out or renewed. Ask <see cref="Owned"/> again.
    /// </summary>
    public event Action? OwnershipChanged;

    /// <summary>
    /// Gives a store to sell in where it <see cref="IPurchaseStore.RunsHere"/>: what a store's package
    /// does as its plugin builds, before the game starts.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game has started, and its store was picked.</exception>
    public void AddStore(IPurchaseStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (_engine is not null)
        {
            throw new InvalidOperationException($"{store.Name} was added after the game started, when the store purchases are made in was picked: add it as the plugin builds.");
        }

        _stores.Add(store);
    }

    /// <summary>
    /// Grants every purchase with <paramref name="grant"/>: adds what was bought to the player, and
    /// saves it. Once it returns, the purchase is finished with the store; where it throws, the
    /// purchase isn't finished, and comes to it again. Given once, as the game's plugin builds.
    /// </summary>
    /// <exception cref="InvalidOperationException">A handler was given already: purchases are granted in one place.</exception>
    public void OnBought(Action<Purchase> grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        OnBought(purchase =>
        {
            grant(purchase);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Grants every purchase with <paramref name="grant"/>, which may wait, for the game's server to
    /// keep it: once its task finishes, the purchase is finished with the store; where it fails, the
    /// purchase isn't finished, and comes to it again. Given once, as the game's plugin builds.
    /// </summary>
    /// <exception cref="InvalidOperationException">A handler was given already: purchases are granted in one place.</exception>
    public void OnBought(Func<Purchase, Task> grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (_grant is not null)
        {
            throw new InvalidOperationException("Purchases are granted in one place, and OnBought was given a handler already: grant every product there.");
        }

        _grant = grant;
        if (_engine is not null && _waiting.Count > 0)
        {
            Post(DeliverWaiting);
        }
    }

    /// <summary>
    /// The products as the store sells them now - titles, descriptions and prices in the player's own
    /// language and currency - for a shop to show; asked each time, since prices change.
    /// </summary>
    public Task<ProductsResult> Products() => OnEngine(async () =>
    {
        ProductsResult found = await Ask(store => store.Products(_stopping), failure => new ProductsResult([], failure));
        Noted(found.Failure);
        return found;
    });

    /// <summary>
    /// Buys <paramref name="product"/>, as the store asks the player. Where it is bought, it is handed
    /// to the handler given to <see cref="OnBought(Action{Purchase})"/> and granted before this
    /// returns.
    /// </summary>
    /// <returns>How it ended: bought, deferred until it is paid, cancelled by the player, or failed and why.</returns>
    public Task<BuyResult> Buy(ProductKey product) => OnEngine(() => Buying(product));

    /// <summary>
    /// Whether the player owns <paramref name="product"/>: a non-consumable bought, or a subscription
    /// that runs. <see cref="Ownership.Unknown"/> where the store couldn't be asked.
    /// </summary>
    public async Task<Ownership> Owns(ProductKey product) => (await Owned().ConfigureAwait(false)).Of(product);

    /// <summary>
    /// Whether the player has <paramref name="reward"/> through a product they own that gives it: no
    /// ads, through No Ads or a Starter Pack. <see cref="Ownership.Unknown"/> where the store couldn't be asked.
    /// </summary>
    public async Task<Ownership> Owns(RewardKey reward) => (await Owned().ConfigureAwait(false)).Of(reward);

    /// <summary>What the player owns, as the store says now: non-consumables bought, and subscriptions that run.</summary>
    public Task<OwnedResult> Owned() => OnEngine(async () =>
    {
        OwnedResult owned = await Ask(store => store.Owned(_stopping), failure => new OwnedResult([], failure));
        Noted(owned.Failure);
        return Given(owned);
    });

    /// <summary>
    /// Asks the store for what the player bought, on this device and others: what a Restore Purchases
    /// button does, which may ask the player to sign in, so only when they press it. Purchases it
    /// finds unfinished are granted.
    /// </summary>
    /// <returns>What the player owns after.</returns>
    public Task<OwnedResult> Restore() => OnEngine(async () =>
    {
        OwnedResult owned = await Ask(store => store.Restore(_stopping), failure => new OwnedResult([], failure));
        Noted(owned.Failure);
        return Given(owned);
    });

    /// <summary>The products as a store is handed them: those with a name and an id.</summary>
    internal static IReadOnlyList<StoreProduct> CatalogOf(PurchasesSettings settings) =>
        [.. settings.Products
            .Where(product => product.Name.Length > 0 && product.Id.Length > 0)
            .Select(product => new StoreProduct(new ProductKey(product.Name), product.Id, product.Kind))];

    /// <summary>What each product gives, copied, so a grant changes nothing of the settings.</summary>
    internal static IReadOnlyDictionary<ProductKey, IReadOnlyList<RewardAmount>> GivesOf(PurchasesSettings settings)
    {
        var gives = new Dictionary<ProductKey, IReadOnlyList<RewardAmount>>();
        foreach (ProductDefinition product in settings.Products.Where(product => product.Name.Length > 0))
        {
            gives.TryAdd(new ProductKey(product.Name), Copied(product.Gives));
        }

        return gives;
    }

    /// <summary>The store to sell in: <paramref name="editorStore"/> in the editor, else the first given that runs here.</summary>
    internal IPurchaseStore? Pick(bool inEditor, IPurchaseStore? editorStore) =>
        inEditor ? editorStore : _stores.FirstOrDefault(store => store.RunsHere);

    /// <summary>
    /// Starts selling in <paramref name="store"/>: from the game's code on the engine thread, which
    /// every call comes back to, until <paramref name="stopping"/>; the store reached at once, so what
    /// was left unfinished is granted. Calls can be made as soon as it returns its task, the store
    /// still being reached.
    /// </summary>
    internal async Task Start(IPurchaseStore? store, CancellationToken stopping)
    {
        _engine = SynchronizationContext.Current
            ?? throw new InvalidOperationException("Purchases start from the game's code, on the engine thread.");
        _stopping = stopping;
        _store = store;
        _started.TrySetResult();
        if (store is null)
        {
            if (_catalog.Count > 0)
            {
                Log.Write(LogSeverity.Info, Source, NoStoreHere.Message);
            }

            return;
        }

        if (await Connect() is { } failed)
        {
            Log.Write(LogSeverity.Warning, Source, $"{store.Name} could not be reached as the game started, and is tried again as the game next asks: {failed}");
        }
    }

    private async Task<BuyResult> Buying(ProductKey key)
    {
        if (_catalog.FirstOrDefault(product => product.Key == key) is not { } product)
        {
            return Failed(new PurchaseFailure(PurchaseError.UnknownProduct, $"No product in Project Settings > Purchases is called {key.Name}, with an id."));
        }

        if (_store is not { } store)
        {
            return Failed(NoStoreHere);
        }

        if (product.Kind == ProductKind.Consumable
            && (_waiting.Exists(waiting => waiting.Product.Key == key) || _delivering.Values.Any(delivering => delivering.Product.Key == key)))
        {
            return Failed(new PurchaseFailure(PurchaseError.AlreadyOwned, $"{key} was bought and isn't granted yet; it can be bought again once it is."));
        }

        if (!_buying.Add(key))
        {
            return Failed(new PurchaseFailure(PurchaseError.Busy, $"{key} is being bought already."));
        }

        try
        {
            StoreBuy bought = await Ask(selling => selling.Buy(product, Account, _stopping), failure => new StoreBuy(BuyOutcome.Failed, null, failure));
            Noted(bought.Failure);
            switch (bought.Outcome)
            {
                case BuyOutcome.Bought when bought.Purchase is { } paid:
                    bool granted = await Deliver(paid);
                    return new BuyResult(BuyOutcome.Bought, PurchaseOf(paid)) { Granted = granted };
                case BuyOutcome.Bought:
                    return Failed(new PurchaseFailure(PurchaseError.Other, $"{store.Name} said {key} was bought, and gave no purchase."));
                case BuyOutcome.Deferred or BuyOutcome.Cancelled:
                    return new BuyResult(bought.Outcome);
                default:
                    return Failed(bought.Failure ?? new PurchaseFailure(PurchaseError.Other, $"{store.Name} did not say why it couldn't be bought."));
            }
        }
        finally
        {
            _buying.Remove(key);
        }

        static BuyResult Failed(PurchaseFailure failure) => new(BuyOutcome.Failed, null, failure);
    }

    /// <summary>Asks the store, reached first; what it throws, and no store at all, made failures.</summary>
    private async Task<T> Ask<T>(Func<IPurchaseStore, Task<T>> asking, Func<PurchaseFailure, T> failed)
    {
        if (_store is not { } store)
        {
            return failed(NoStoreHere);
        }

        if (await Connect() is { } unreached)
        {
            return failed(unreached);
        }

        try
        {
            return await asking(store);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            return failed(Thrown(store, thrown));
        }
    }

    private Task<PurchaseFailure?> Connect()
    {
        if (_connected)
        {
            return Task.FromResult<PurchaseFailure?>(null);
        }

        if (_connecting is { IsCompleted: false } under)
        {
            return under;
        }

        return _connecting = Connecting(_store!);
    }

    private async Task<PurchaseFailure?> Connecting(IPurchaseStore store)
    {
        PurchaseFailure? failed;
        try
        {
            failed = await store.Connect(_catalog, _events, _stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            failed = Thrown(store, thrown);
        }

        _connected = failed is null;
        return failed;
    }

    /// <summary>Takes note of a failure: one that says the store isn't reached has it reached again before the next call.</summary>
    private void Noted(PurchaseFailure? failure)
    {
        if (failure?.Error == PurchaseError.NotConnected)
        {
            _connected = false;
        }
    }

    private static PurchaseFailure Thrown(IPurchaseStore store, Exception thrown) =>
        new(PurchaseError.Other, $"{store.Name} failed: {thrown.Message}");

    /// <summary>Grants a purchase the store told of and finishes it, or finishes it where it was granted before.</summary>
    /// <returns>Whether it is granted.</returns>
    private Task<bool> Deliver(StorePurchase bought)
    {
        string transaction = bought.TransactionId;
        if (_delivering.TryGetValue(transaction, out (StoreProduct Product, Task<bool> Granting) under))
        {
            return under.Granting;
        }

        Task<bool> granting = Delivering(bought);

        // Held while it waits, so the same purchase told of meanwhile waits on it; it lets go of
        // itself as it ends, which is after this, as what it waits on comes back as a post.
        if (!granting.IsCompleted)
        {
            _delivering[transaction] = (bought.Product, granting);
        }

        return granting;
    }

    private async Task<bool> Delivering(StorePurchase bought)
    {
        string transaction = bought.TransactionId;
        try
        {
            if (_finishedNow.Contains(transaction))
            {
                return true;
            }

            if (_ledger.WasGranted(transaction))
            {
                await Finish(bought);
                return true;
            }

            if (_grant is not { } grant)
            {
                if (!_waiting.Exists(waiting => waiting.TransactionId == transaction))
                {
                    _waiting.Add(bought);
                }

                if (!_saidUngranted)
                {
                    _saidUngranted = true;
                    Log.Write(LogSeverity.Warning, Source, $"{bought.Product.Key} was bought, and nothing grants it: give Purchases.OnBought a handler as the game's plugin builds. Until then it waits, unfinished.");
                }

                return false;
            }

            try
            {
                await grant(PurchaseOf(bought));
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception thrown) when (thrown is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, Source, $"{bought.Product.Key} ({transaction}) was not granted, so it isn't finished, and comes to OnBought again: {thrown.Message}");
                return false;
            }

            _ledger.Granted(transaction);
            await Finish(bought);
            return true;
        }
        finally
        {
            _delivering.Remove(transaction);
        }
    }

    private async Task Finish(StorePurchase bought)
    {
        IPurchaseStore store = _store!;
        PurchaseFailure? failed;
        try
        {
            failed = await store.Finish(bought, _stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            failed = Thrown(store, thrown);
        }

        if (failed is null)
        {
            _finishedNow.Add(bought.TransactionId);
            _ledger.Finished(bought.TransactionId);
            return;
        }

        Noted(failed);
        Log.Write(LogSeverity.Warning, Source, $"{bought.Product.Key} ({bought.TransactionId}) was granted and could not be finished with {store.Name}, which tells of it again; it is finished then, not granted twice: {failed}");
    }

    private Purchase PurchaseOf(StorePurchase bought) => new()
    {
        Product = bought.Product.Key,
        ProductId = bought.Product.Id,
        Kind = bought.Product.Kind,
        Gives = GivesOf(bought.Product.Key),
        TransactionId = bought.TransactionId,
        Time = bought.Time,
        Store = _store?.Name ?? string.Empty,
        Receipt = bought.Receipt,
        Account = bought.Account,
    };

    /// <summary>What <paramref name="product"/> gives, a copy each time, so what a grant changes of one purchase's is its own.</summary>
    private IReadOnlyList<RewardAmount> GivesOf(ProductKey product) =>
        _gives.TryGetValue(product, out IReadOnlyList<RewardAmount>? gives) ? Copied(gives) : [];

    private static RewardAmount[] Copied(IEnumerable<RewardAmount> gives) =>
        [.. gives.Select(given => new RewardAmount { Reward = given.Reward, Amount = given.Amount })];

    /// <summary>What the store says is owned, each product with what it gives.</summary>
    private OwnedResult Given(OwnedResult owned) =>
        owned with { Products = [.. owned.Products.Select(product => product with { Gives = GivesOf(product.Product) })] };

    private void DeliverWaiting()
    {
        StorePurchase[] waiting = [.. _waiting];
        _waiting.Clear();
        foreach (StorePurchase bought in waiting)
        {
            _ = Deliver(bought);
        }
    }

    private void RaiseChanged()
    {
        try
        {
            OwnershipChanged?.Invoke();
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            Log.Write(LogSeverity.Warning, Source, $"What the game does as ownership changes failed: {thrown.Message}");
        }
    }

    private void Post(Action action) => _engine!.Post(static state => ((Action)state!)(), action);

    /// <summary>
    /// Runs <paramref name="work"/> on the engine thread - at once where this is it, else as the next
    /// frame's posted code - once the game has started and its store was picked.
    /// </summary>
    private async Task<T> OnEngine<T>(Func<Task<T>> work)
    {
        await _started.Task.ConfigureAwait(false);
        SynchronizationContext engine = _engine!;
        if (SynchronizationContext.Current == engine)
        {
            return await work();
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration stopped = _stopping.Register(() => done.TrySetCanceled(_stopping));
        engine.Post(static state => _ = ((Func<Task>)state!)(), (Func<Task>)Run);
        return await done.Task.ConfigureAwait(false);

        async Task Run()
        {
            try
            {
                done.TrySetResult(await work());
            }
            catch (OperationCanceledException)
            {
                done.TrySetCanceled();
            }
            catch (Exception thrown)
            {
                done.TrySetException(thrown);
            }
        }
    }

    /// <summary>What the store is told to tell, taken to the engine thread.</summary>
    private sealed class Events(Purchases purchases) : IStoreEvents
    {
        public void Arrived(StorePurchase purchase)
        {
            ArgumentNullException.ThrowIfNull(purchase);
            purchases.Post(() => _ = purchases.Deliver(purchase));
        }

        public void OwnershipChanged() => purchases.Post(purchases.RaiseChanged);
    }
}
