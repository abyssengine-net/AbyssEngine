# The Test Store

When you play in the editor, the game buys in the Test Store. It sells each product for the title and price under **Test** in **Project Settings ▸ Purchases**, and it lets you try what real stores do that your game has to handle.

## Buying

When the game buys, **Window ▸ Purchases ▸ Test Store** opens and asks how the purchase ends:

| Button | What the game gets |
| --- | --- |
| **Buy** | `Bought`. Your handler grants it. |
| **Cancel** | `Cancelled`. |
| **Defer Payment** | `Deferred`, as when a parent must approve. The purchase waits under **Waiting for Payment**. |
| **Decline Payment** | `Failed`, with `PaymentDeclined`. |
| **Not Connected** | `Failed`, with `NotConnected`. |
| **Not Allowed** | `Failed`, with `NotAllowed`. |

Tick **Buy Without Asking** to buy at once, without the question.

## What it keeps

The Test Store keeps its purchases in the project's `cache/test-store.json`, so they last after Stop and after the editor closes, as a real store's do:

- **Waiting for Payment**: deferred purchases. **Approve** pays for one, and the game's handler grants it, now if the game is playing or at the next Play. **Decline** drops it.
- **Not Finished**: purchases paid for that the game hasn't granted yet. Stop the game before your handler finishes, and the purchase comes back at the next Play.
- **Owned**: non-consumables and subscriptions. **Refund** takes back a non-consumable, and **Run Out** ends a subscription. The game gets `OwnershipChanged`.

**Bought Outside the Game** buys a product as if on another device or the store's page. It comes to your handler without a `Buy`.

**Forget Every Purchase** starts again with nothing bought, as a new account would. The game still remembers what it granted in its own player's data (`cache/preferences` in the project), so a purchase is never granted twice.

## Failures

| Option | What it tries |
| --- | --- |
| **Offline** | Every call fails with `NotConnected`, and ownership is `Unknown`. |
| **Fail Finishing** | Purchases are granted but can't be finished. They're finished later without being granted again. |

## See also

- [In-app purchases](purchases.md)
- [Stores](stores.md)
