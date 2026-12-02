# PurchaseError

Enum in `Abyss.Purchases`, from `Abyss.Purchases`.

What kind of thing kept the store from doing what was asked.

```csharp
public enum PurchaseError
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NoStore` | 0 | Nothing sells where the game runs: no store's package in the game is for this platform. |
| `NotConnected` | 1 | The store can't be reached now: no network, or the store's app is busy. Trying again later can work. |
| `NotAllowed` | 2 | Purchases are turned off here: by parental controls, or with no account signed in to the store. |
| `UnknownProduct` | 3 | The store doesn't sell the product: it isn't set up there, or isn't in Project Settings \> Purchases. |
| `AlreadyOwned` | 4 | The player has it already: a non-consumable they bought, a subscription that runs, or a consumable whose last purchase isn't granted yet. |
| `Busy` | 5 | The same product is being bought already, or waits for payment. |
| `PaymentDeclined` | 6 | The store didn't take the payment. |
| `Cancelled` | 7 | The player cancelled what the store asked of them, such as signing in to restore. |
| `Unverified` | 8 | The store's proof of a purchase didn't check out. |
| `Other` | 9 | Something else; the message says what. |
