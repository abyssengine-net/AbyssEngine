# Ownership

Enum in `Abyss.Purchases`, from `Abyss.Purchases`.

Whether the player owns a product, as far as the store could say.

```csharp
public enum Ownership
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unknown` | 0 | The store couldn't be asked: offline, or not signed in. Not that it isn't owned: keep what the game last knew, and ask again later. |
| `NotOwned` | 1 | Not owned: never bought, refunded, a subscription run out, or a consumable, which is never owned. |
| `Owned` | 2 | Owned: a non-consumable bought, or a subscription that runs. |
