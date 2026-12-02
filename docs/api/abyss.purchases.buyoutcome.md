# BuyOutcome

Enum in `Abyss.Purchases`, from `Abyss.Purchases`.

How a [`Purchases.Buy`](abyss.purchases.purchases.md#buy) ended.

```csharp
public enum BuyOutcome
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Bought` | 0 | Paid for, and handed to [`OnBought`](abyss.purchases.purchases.md#onbought) before `Buy` returned; [`BuyResult.Granted`](abyss.purchases.buyresult.md#granted) says whether it was granted. |
| `Deferred` | 1 | Waiting for payment or for someone's approval: a parent asked to approve it, or a payment made later in cash. Nothing is granted yet; once it is paid, it comes to [`OnBought`](abyss.purchases.purchases.md#onbought), perhaps after the game is next started. |
| `Cancelled` | 2 | The player changed their mind; nothing was bought. |
| `Failed` | 3 | It could not be bought; [`BuyResult.Failure`](abyss.purchases.buyresult.md#failure) says why. |
