# ProductKind

Enum in `Abyss.Purchases`, from `Abyss.Purchases`.

What buying a product gives the player.

```csharp
public enum ProductKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Consumable` | 0 | Used up and bought again: coins, gems, a life. Granted once for each purchase, and never owned. |
| `NonConsumable` | 1 | Bought once and kept: a level pack, no ads. Owned from then on, on each of the player's devices. |
| `Subscription` | 2 | Owned while it is paid for, and renewed by the store: a season pass, a membership. |
