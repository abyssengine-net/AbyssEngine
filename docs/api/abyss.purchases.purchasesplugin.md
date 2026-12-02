# PurchasesPlugin

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

Purchases as a plugin: the [`Purchases`](abyss.purchases.purchases.md) service, made each time the game plays from Project Settings \> Purchases, and its store picked as the game starts - the Test Store in the editor, else the one a store's package added for where the game runs.

```csharp
public sealed class PurchasesPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a store's, and before the game's own, so each finds the service as it builds: a store's package to add its store, the game to give it what grants a purchase.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
