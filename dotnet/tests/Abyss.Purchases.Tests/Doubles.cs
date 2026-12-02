using Abyss.Core;

namespace Abyss.Purchases.Tests;

/// <summary>
/// The engine thread, as a test stands in for it: what is posted to it waits until the test pumps it,
/// on the test's own thread, as a game's posted code waits for the next frame.
/// </summary>
internal sealed class Pump : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

    /// <summary>How many callbacks it ran, all told.</summary>
    public int Ran { get; private set; }

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (_posted)
        {
            _posted.Enqueue((d, state));
        }
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs <paramref name="code"/> as the engine thread's: what it awaits comes back here.</summary>
    public T Within<T>(Func<T> code)
    {
        SynchronizationContext? before = Current;
        SetSynchronizationContext(this);
        try
        {
            return code();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }

    /// <summary>Runs what was posted, and what that posts, until nothing is.</summary>
    public void Drain()
    {
        Within(() =>
        {
            for (int ran = 0; ran < 10_000; ran++)
            {
                (SendOrPostCallback Callback, object? State) posted;
                lock (_posted)
                {
                    if (!_posted.TryDequeue(out posted))
                    {
                        return 0;
                    }
                }

                Ran++;
                posted.Callback(posted.State);
            }

            throw new InvalidOperationException("Code kept posting more.");
        });
    }

    /// <summary>Pumps until <paramref name="task"/> is done, for at most two seconds of code on other threads.</summary>
    public async Task<T> Until<T>(Task<T> task)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(2);
        Drain();
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(1);
            Drain();
        }

        Assert.True(task.IsCompleted, "it never finished");
        return await task;
    }
}

/// <summary>A store a test scripts: what it answers, and what it was asked.</summary>
internal sealed class FakeStore : IPurchaseStore
{
    private int _next;

    public string Name => "Fake Store";

    public bool RunsHere { get; set; } = true;

    /// <summary>Why reaching it fails; null where it is reached.</summary>
    public PurchaseFailure? Unreachable { get; set; }

    /// <summary>How many times it was reached, or tried.</summary>
    public int Connects { get; private set; }

    /// <summary>What it tells the game of, once reached.</summary>
    public IStoreEvents? Events { get; private set; }

    /// <summary>What it was handed to sell.</summary>
    public IReadOnlyList<StoreProduct> Selling { get; private set; } = [];

    /// <summary>Purchases paid for and not finished, told of as it is reached.</summary>
    public List<StorePurchase> Unfinished { get; } = [];

    /// <summary>How a purchase ends; bought, by default.</summary>
    public Func<StoreProduct, StoreBuy>? Buying { get; set; }

    /// <summary>A purchase that waits until the test ends it; null for none.</summary>
    public TaskCompletionSource<StoreBuy>? Held { get; set; }

    /// <summary>The purchases finished, in order.</summary>
    public List<string> Finished { get; } = [];

    /// <summary>Why finishing fails; null where it doesn't.</summary>
    public PurchaseFailure? FinishFails { get; set; }

    /// <summary>What it says is owned.</summary>
    public OwnedResult Owning { get; set; } = new([]);

    /// <summary>How many times it was asked to restore.</summary>
    public int Restores { get; private set; }

    /// <summary>A purchase of <paramref name="product"/>, paid for now.</summary>
    public StorePurchase Paid(StoreProduct product) => new(product, $"fake-{++_next}", DateTimeOffset.UtcNow) { Receipt = "signed" };

    public Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping)
    {
        Connects++;
        if (Unreachable is not null)
        {
            return Task.FromResult<PurchaseFailure?>(Unreachable);
        }

        Selling = products;
        Events = events;
        foreach (StorePurchase unfinished in Unfinished)
        {
            events.Arrived(unfinished);
        }

        return Task.FromResult<PurchaseFailure?>(null);
    }

    public Task<ProductsResult> Products(CancellationToken stopping) =>
        Task.FromResult(new ProductsResult([.. Selling.Select(product => new ProductInfo
        {
            Product = product.Key,
            Id = product.Id,
            Kind = product.Kind,
            Title = product.Key.Name,
            Price = "$1.00",
            Amount = 1m,
            Currency = "USD",
        })]));

    public Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping)
    {
        if (Held is not null)
        {
            return Held.Task;
        }

        StoreBuy bought = Buying?.Invoke(product) ?? new StoreBuy(BuyOutcome.Bought, Paid(product) with { Account = account });
        if (bought.Purchase is not null)
        {
            Unfinished.Add(bought.Purchase);
        }

        return Task.FromResult(bought);
    }

    public Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping)
    {
        if (FinishFails is not null)
        {
            return Task.FromResult<PurchaseFailure?>(FinishFails);
        }

        Finished.Add(purchase.TransactionId);
        Unfinished.RemoveAll(unfinished => unfinished.TransactionId == purchase.TransactionId);
        return Task.FromResult<PurchaseFailure?>(null);
    }

    public Task<OwnedResult> Owned(CancellationToken stopping) => Task.FromResult(Owning);

    public Task<OwnedResult> Restore(CancellationToken stopping)
    {
        Restores++;
        foreach (StorePurchase unfinished in Unfinished)
        {
            Events?.Arrived(unfinished);
        }

        return Task.FromResult(Owning);
    }
}

/// <summary>The player's data a ledger is kept in, as text in memory, or nowhere to be written.</summary>
internal sealed class Kept
{
    public string? Text { get; set; }

    /// <summary>Whether reading and writing fail, as with no folder for the player's data.</summary>
    public bool Refuses { get; set; }

    public PurchaseLedger Ledger() => new(
        () => Refuses ? throw new IOException("no folder") : Text,
        text => Text = Refuses ? throw new IOException("no folder") : text);
}

/// <summary>A window's draw, as a list of what it was asked for, pressing the one button or toggle named.</summary>
internal sealed class Pressing(string? pressed = null) : EditorUi
{
    public List<string> Said { get; } = [];

    /// <summary>The label of each field, button and row drawn: its identity in the window, as <see cref="EditorUi"/> says.</summary>
    public List<string> Ids { get; } = [];

    public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

    public override bool Number(string label, ref float value) => Done($"number {label}", label);

    public override bool Number(string label, ref int value) => Done($"number {label}", label);

    public override bool Toggle(string label, ref bool value)
    {
        Said.Add($"toggle {label} {value}");
        Ids.Add(label);
        if (label != pressed)
        {
            return false;
        }

        value = !value;
        return true;
    }

    public override bool Text(string label, ref string value) => Done($"text {label}", label);

    public override bool Button(string label)
    {
        Said.Add($"button {label}");
        Ids.Add(label);
        return label == pressed;
    }

    public override void Command(string label, Action<World> run) => Done($"command {label}", label);

    public override void Heading(string text) => Done($"heading {text}");

    public override void Label(string text) => Done($"label {text}");

    public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text} {icon} {pick}", text);

    public override void Separator() => Done("separator");

    private bool Done(string what, string? id = null)
    {
        Said.Add(what);
        if (id is not null)
        {
            Ids.Add(id);
        }

        return false;
    }
}
