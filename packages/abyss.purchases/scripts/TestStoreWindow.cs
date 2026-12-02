using Abyss.Core;

namespace Abyss.Purchases;

/// <summary>
/// The Test Store's window: how it behaves, the purchase the game asked for and the answers to it,
/// what waits for payment, what isn't finished, what is owned, and buying outside the game.
/// </summary>
/// <remarks>
/// Pressing a button changes the store, never the world, mid-draw: what the game is told of it comes
/// back to it as the engine's posted code, between frames.
/// </remarks>
internal static class TestStoreWindow
{
    public static void Draw(EditorUi ui, TestStore store)
    {
        bool offline = store.Offline;
        if (ui.Toggle("Offline", ref offline))
        {
            store.Offline = offline;
        }

        bool failFinishing = store.FailFinishing;
        if (ui.Toggle("Fail Finishing", ref failFinishing))
        {
            store.FailFinishing = failFinishing;
        }

        bool buyWithoutAsking = store.BuyWithoutAsking;
        if (ui.Toggle("Buy Without Asking", ref buyWithoutAsking))
        {
            store.BuyWithoutAsking = buyWithoutAsking;
        }

        if (store.Asking is { } asking)
        {
            ui.Heading($"Buying {asking.Title}");
            ui.Label($"{asking.Product.Id}, {asking.Price}");
            Answer(ui, asking, "Buy", TestAnswer.Buy);
            Answer(ui, asking, "Cancel", TestAnswer.Cancel);
            Answer(ui, asking, "Defer Payment", TestAnswer.Defer);
            Answer(ui, asking, "Decline Payment", TestAnswer.Decline);
            Answer(ui, asking, "Not Connected", TestAnswer.NotConnected);
            Answer(ui, asking, "Not Allowed", TestAnswer.NotAllowed);
        }

        List<TestPurchase> purchases = [.. store.Purchases];
        List<TestPurchase> deferred = [.. purchases.Where(purchase => purchase.State == TestPurchaseState.Deferred)];
        if (deferred.Count > 0)
        {
            ui.Heading("Waiting for Payment");
            foreach (TestPurchase purchase in deferred)
            {
                ui.Row($"{store.TitleOf(purchase)} ({purchase.TransactionId})##waiting", EditorIcon.Info);
                if (ui.Button($"Approve##{purchase.TransactionId}"))
                {
                    store.Approve(purchase);
                }

                if (ui.Button($"Decline##{purchase.TransactionId}"))
                {
                    store.Decline(purchase);
                }
            }
        }

        List<TestPurchase> unfinished = [.. purchases.Where(purchase => purchase.State == TestPurchaseState.Paid)];
        if (unfinished.Count > 0)
        {
            ui.Heading("Not Finished");
            foreach (TestPurchase purchase in unfinished)
            {
                // A non-consumable not finished is owned too, and listed again under Owned.
                ui.Row($"{store.TitleOf(purchase)} ({purchase.TransactionId})##unfinished", EditorIcon.Warning);
            }
        }

        List<TestPurchase> owned = [.. purchases.Where(purchase => purchase.Kind != ProductKind.Consumable && purchase.State is TestPurchaseState.Paid or TestPurchaseState.Finished)];
        if (owned.Count > 0)
        {
            ui.Heading("Owned");
            foreach (TestPurchase purchase in owned)
            {
                ui.Row($"{store.TitleOf(purchase)} ({purchase.TransactionId})##owned", EditorIcon.Check);
                string takeBack = purchase.Kind == ProductKind.Subscription ? "Run Out" : "Refund";
                if (ui.Button($"{takeBack}##{purchase.TransactionId}"))
                {
                    store.TakeBack(purchase);
                }
            }
        }

        IReadOnlyList<StoreProduct> catalog = store.Catalog;
        if (catalog.Count > 0)
        {
            ui.Heading("Bought Outside the Game");
            foreach (StoreProduct product in catalog)
            {
                if (ui.Button($"{store.TitleOf(product)}##outside {product.Id}"))
                {
                    store.BuyOutside(product);
                }
            }
        }

        if (purchases.Count > 0)
        {
            ui.Separator();
            if (ui.Button("Forget Every Purchase"))
            {
                store.Forget();
            }
        }
    }

    private static void Answer(EditorUi ui, TestAsk asking, string label, TestAnswer answer)
    {
        if (ui.Button(label))
        {
            TestStore.Answer(asking, answer);
        }
    }
}
